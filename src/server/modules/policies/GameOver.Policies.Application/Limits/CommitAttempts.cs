using GameOver.BuildingBlocks.Application.Data;

namespace GameOver.Policies.Application.Limits;

// The attempt reads again each time. After the last conflict it throws, so that an event is delivered again.
internal static class CommitAttempts
{
    private const int Max = 3;

    public static async Task Run(
        Func<CancellationToken, Task<CommitResult>> attempt,
        CancellationToken cancellationToken
    )
    {
        for (var number = 0; number < Max; number++)
        {
            var result = await attempt(cancellationToken);
            if (result.Value is ChangesCommitted)
                return;
        }

        throw new InvalidOperationException($"The policy kept changing during {Max} attempts.");
    }
}
