namespace GameOver.BuildingBlocks.Application.Callers;

// Fails closed: until Initialize runs, the caller is anonymous and has no families.
internal sealed class CallerContext : ICallerContext, ICallerContextWriter
{
    private bool _isInitialized;

    public Caller Caller { get; private set; } = new AnonymousCaller();

    public IReadOnlyList<Guid> FamilyIds { get; private set; } = [];

    public void Initialize(Caller caller, IReadOnlyList<Guid> familyIds)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(familyIds);
        if (_isInitialized)
            throw new InvalidOperationException("The caller context is already initialized for this scope.");

        _isInitialized = true;
        Caller = caller;
        FamilyIds = [.. familyIds];
    }
}
