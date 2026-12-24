namespace GameOver.Server.E2ETests.Scenarios;

internal enum StackDecision
{
    Run,
    Skip,
    Fail,
}

// Separate from E2EStack because Assert.Fail also fails a test that catches its exception.
internal static class StackRequirement
{
    public const string OptInVariable = "E2E_RUN";

    // A run writes into the dev database and stops the shared provider, so a running stack alone must not start it.
    public static string? FindMissingOptIn(string? value) =>
        value == "true" ? null : $"The scenarios run only with {OptInVariable}=true.";

    public static StackDecision Decide(string? unavailableReason, string? gitHubActions)
    {
        if (unavailableReason is null)
            return StackDecision.Run;
        return gitHubActions == "true" ? StackDecision.Fail : StackDecision.Skip;
    }
}
