namespace GameOver.ArchitectureTests.Fixtures.Shop.Infrastructure.Payments;

public sealed class ShopHttpLeak
{
    public static HttpRequestMessage Build() => new(HttpMethod.Get, "https://shop.example/payments");
}

public sealed class ShopHttpClientLeak
{
    public static Task<string> Fetch(HttpClient httpClient) =>
        httpClient.GetStringAsync("https://shop.example/payments");
}

public sealed class ShopHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    ) => base.SendAsync(request, cancellationToken);
}
