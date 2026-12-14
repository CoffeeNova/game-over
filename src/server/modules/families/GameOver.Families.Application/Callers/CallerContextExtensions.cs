using GameOver.BuildingBlocks.Application.Callers;

namespace GameOver.Families.Application.Callers;

internal static class CallerContextExtensions
{
    extension(ICallerContext caller)
    {
        // The authorization policy guarantees a parent caller, so anything else is a programming error.
        public Guid RequiredParentId =>
            caller.Caller is ParentCaller parent
                ? parent.ParentId
                : throw new InvalidOperationException("The caller must be a parent.");
    }
}
