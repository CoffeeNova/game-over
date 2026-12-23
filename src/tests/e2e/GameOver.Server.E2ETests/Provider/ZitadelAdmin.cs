using System.Net.Http.Headers;
using System.Text.Json;

namespace GameOver.Server.E2ETests.Provider;

internal sealed class ZitadelAdmin
{
    private readonly HttpClient _http;
    private readonly Uri _authority;
    private readonly string _token;

    public ZitadelAdmin(HttpClient http, Uri authority, string token)
    {
        _http = http;
        _authority = authority;
        _token = token;
    }

    public Task SetEmail(string userId, string email, EmailState state, CancellationToken cancellationToken) =>
        Send(
            HttpMethod.Put,
            $"/management/v1/users/{userId}/email",
            new { email, isEmailVerified = state == EmailState.Verified },
            cancellationToken
        );

    public Task SetFirstName(string userId, string firstName, CancellationToken cancellationToken) =>
        Send(
            HttpMethod.Put,
            $"/management/v1/users/{userId}/profile",
            new
            {
                firstName,
                lastName = "Parent",
                displayName = $"{firstName} Parent",
            },
            cancellationToken
        );

    private async Task<JsonElement> Send(
        HttpMethod method,
        string path,
        object body,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(method, new Uri(_authority, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        request.Content = JsonContent.Create(body);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"{method} {path} gave HTTP {(int)response.StatusCode}.");
        return JsonElement.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
    }
}
