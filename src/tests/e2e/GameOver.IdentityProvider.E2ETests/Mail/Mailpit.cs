using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameOver.IdentityProvider.E2ETests.Mail;

internal sealed class Mailpit
{
    private readonly HttpClient _http;
    private readonly Uri _baseUrl;
    private readonly TimeSpan _timeout;

    public Mailpit(HttpClient http, Uri baseUrl)
        : this(http, baseUrl, TimeSpan.FromSeconds(30)) { }

    internal Mailpit(HttpClient http, Uri baseUrl, TimeSpan timeout)
    {
        _http = http;
        _baseUrl = baseUrl;
        _timeout = timeout;
    }

    public async Task<int> Count(string address, CancellationToken cancellationToken)
    {
        var messages = await Search(address, cancellationToken);
        return messages.Count;
    }

    public Task<MailMessage> WaitForMessage(string address, CancellationToken cancellationToken) =>
        WaitForMessageAfter(address, 0, cancellationToken);

    public async Task<MailMessage> WaitForMessageAfter(
        string address,
        int knownCount,
        CancellationToken cancellationToken
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(knownCount);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        try
        {
            return await Poll(address, knownCount, timeout.Token);
        }
        catch (OperationCanceledException)
            when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"No message arrived for {address} within {_timeout}.");
        }
    }

    public static string ExtractCode(string text)
    {
        var match = Regex.Match(text, @"[?&]code=(?<code>[A-Za-z0-9]{6})(?:&|[\s)])", RegexOptions.CultureInvariant);
        if (!match.Success)
            throw new InvalidOperationException("The verification email does not contain a code.");
        return match.Groups["code"].Value;
    }

    private async Task<MailMessage> Poll(string address, int knownCount, CancellationToken cancellationToken)
    {
        while (true)
        {
            var messages = await Search(address, cancellationToken);
            if (messages.Count > knownCount)
            {
                var latest = messages.OrderByDescending(message => message.Created).First();
                return await Get(latest.Id, cancellationToken);
            }
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
    }

    private async Task<List<MessageSummary>> Search(string address, CancellationToken cancellationToken)
    {
        var query = Uri.EscapeDataString($"to:\"{address}\"");
        var uri = new Uri(_baseUrl, $"/api/v1/search?query={query}");
        using var response = await _http.GetAsync(uri, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await ReadJson(response, cancellationToken);
        return
        [
            .. document
                .RootElement.GetProperty("messages")
                .EnumerateArray()
                .Where(item => HasRecipient(item, address))
                .Select(item => new MessageSummary(
                    RequiredString(item, "ID"),
                    item.GetProperty("Created").GetDateTimeOffset()
                )),
        ];
    }

    private async Task<MailMessage> Get(string id, CancellationToken cancellationToken)
    {
        var uri = new Uri(_baseUrl, $"/api/v1/message/{Uri.EscapeDataString(id)}");
        using var response = await _http.GetAsync(uri, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await ReadJson(response, cancellationToken);
        return new MailMessage(
            RequiredString(document.RootElement, "ID"),
            RequiredString(document.RootElement, "Text")
        );
    }

    private static bool HasRecipient(JsonElement item, string address) =>
        item.GetProperty("To")
            .EnumerateArray()
            .Any(recipient =>
                string.Equals(RequiredString(recipient, "Address"), address, StringComparison.OrdinalIgnoreCase)
            );

    private static async Task<JsonDocument> ReadJson(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private static string RequiredString(JsonElement root, string name) =>
        root.GetProperty(name).GetString() ?? throw new InvalidOperationException($"Missing Mailpit field: {name}");

    private sealed record MessageSummary(string Id, DateTimeOffset Created);
}
