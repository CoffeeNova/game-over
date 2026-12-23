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
    public static StackDecision Decide(string? unavailableReason, string? gitHubActions)
    {
        if (unavailableReason is null)
            return StackDecision.Run;
        return gitHubActions == "true" ? StackDecision.Fail : StackDecision.Skip;
    }
}
