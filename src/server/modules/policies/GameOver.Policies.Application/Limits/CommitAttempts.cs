namespace GameOver.Policies.Application.Limits;

// For changes made by an event: the attempt reads again each time. After the last conflict the event is delivered later.
internal static class CommitAttempts
{
    private const int Max = 3;

    public static async Task Run(
        Func<CancellationToken, Task<PolicyCommitResult>> attempt,
        CancellationToken cancellationToken
    )
    {
        for (var number = 0; number < Max; number++)
        {
            var result = await attempt(cancellationToken);
            if (result.Value is PolicyCommitted)
                return;
        }

        throw new InvalidOperationException($"The policy kept changing during {Max} attempts.");
    }
}
