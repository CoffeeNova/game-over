using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using GameOver.Server.E2ETests.Api;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Devices;

internal sealed class SimulatedPc : IDisposable
{
    private static readonly TimeSpan _tokenTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan _tokenRetryInterval = TimeSpan.FromMilliseconds(500);

    private readonly ApiClient _api;
    private readonly HttpClient _http;
    private readonly string _osVersion;
    private readonly string _clientVersion;
    private readonly string _address = NewAddress();
    private Guid? _pairingId;
    private string? _accessToken;

    public SimulatedPc(ApiClient api, HttpClient http, string osVersion = "Windows 11", string clientVersion = "1.0")
    {
        _api = api;
        _http = http;
        _osVersion = osVersion;
        _clientVersion = clientVersion;
    }

    public RSA Key { get; } = RSA.Create(2048);

    public Task<ApiReply> SendStart(CancellationToken cancellationToken)
    {
        var body = new
        {
            publicKey = Key.ExportSubjectPublicKeyInfoPem(),
            osVersion = _osVersion,
            clientVersion = _clientVersion,
        };
        var request = new ApiRequest(HttpMethod.Post, ApiPaths.PairingRequests)
        {
            ClientAddress = _address,
            Body = body,
        };
        return _api.Send(request, cancellationToken);
    }

    public async Task<PairingRequestResponse> Start(CancellationToken cancellationToken)
    {
        var reply = await SendStart(cancellationToken);
        if (reply.Status == HttpStatusCode.TooManyRequests)
            throw StartLimited();
        var pairing = reply.Require(HttpStatusCode.Created, "Starting a pairing").Read<PairingRequestResponse>();
        _pairingId = pairing.PairingId;
        return pairing;
    }

    public Task<ApiReply> Poll(CancellationToken cancellationToken)
    {
        var pairingId = _pairingId ?? throw new InvalidOperationException("The PC has not started a pairing.");
        var request = new ApiRequest(HttpMethod.Get, $"{ApiPaths.PairingRequests}/{pairingId}")
        {
            ClientAddress = _address,
        };
        return _api.Send(request, cancellationToken);
    }

    public async Task<PairingStatusResponse> PollStatus(CancellationToken cancellationToken)
    {
        var reply = await Poll(cancellationToken);
        return reply.Require(HttpStatusCode.OK, "Polling a pairing").Read<PairingStatusResponse>();
    }

    public async Task<PairingIdentityResponse> ReadIdentity(CancellationToken cancellationToken)
    {
        var status = await PollStatus(cancellationToken);
        return status.Identity ?? throw new InvalidOperationException($"The pairing is {status.Status}.");
    }

    public async Task<ProviderReply> RequestToken(
        PairingIdentityResponse identity,
        RSA key,
        CancellationToken cancellationToken
    )
    {
        using var content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = DeviceAssertion.Create(identity, key, DateTimeOffset.UtcNow),
                ["scope"] = string.Join(' ', identity.Scopes),
            }
        );
        using var response = await _http.PostAsync(identity.TokenEndpoint, content, cancellationToken);
        return await ToReply(response, cancellationToken);
    }

    // A new key can take a moment to become usable at the provider.
    public async Task<ProviderReply> RequestTokenWhenReady(
        PairingIdentityResponse identity,
        CancellationToken cancellationToken
    )
    {
        ProviderReply? reply = null;
        await Polling.Until(
            async token =>
            {
                reply = await RequestToken(identity, Key, token);
                return reply.Status == HttpStatusCode.OK;
            },
            _tokenTimeout,
            _tokenRetryInterval,
            cancellationToken
        );
        return reply!;
    }

    public async Task<string> AccessToken(CancellationToken cancellationToken) =>
        _accessToken ??= await RequestAccessToken(cancellationToken);

    public void Dispose()
    {
        Key.Dispose();
    }

    private async Task<string> RequestAccessToken(CancellationToken cancellationToken)
    {
        var identity = await ReadIdentity(cancellationToken);
        var reply = await RequestTokenWhenReady(identity, cancellationToken);
        return reply.AccessToken
            ?? throw new InvalidOperationException($"The provider gave no device token ({reply}).");
    }

    private static InvalidOperationException StartLimited() =>
        new("The API limited a pairing start of a new address. Start the api service with docker-compose.e2e.yml.");

    // While the provider is down, the proxy in front of it answers without JSON.
    private static async Task<ProviderReply> ToReply(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = response.StatusCode;
        if (response.Content.Headers.ContentType?.MediaType != "application/json")
            return new ProviderReply(status, [], null);
        var json = JsonElement.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var token = json.TryGetProperty("access_token", out var value) ? value.GetString() : null;
        return new ProviderReply(status, [.. json.EnumerateObject().Select(property => property.Name)], token);
    }

    // 198.18.0.0/15 is reserved for benchmarks (RFC 2544), so no real client has such an address.
    private static string NewAddress() =>
        $"198.{RandomNumberGenerator.GetInt32(18, 20)}.{RandomNumberGenerator.GetInt32(256)}.{RandomNumberGenerator.GetInt32(1, 255)}";
}
