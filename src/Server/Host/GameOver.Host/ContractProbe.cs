namespace GameOver.Host;

// Throwaway probe for verifying the API contract workflow (E01-F04-S07). Never merged.
internal static class ContractProbe
{
    extension(WebApplication app)
    {
        public WebApplication MapContractProbe()
        {
            app.MapGet("/api/v1/contract-probe", () => TypedResults.Ok(new ContractProbeResponse("probe", 1)));
            return app;
        }
    }
}

internal sealed record ContractProbeResponse(string Name, int Count)
{
    public string? Note { get; init; }
}
