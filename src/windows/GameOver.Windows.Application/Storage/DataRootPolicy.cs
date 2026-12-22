namespace GameOver.Windows.Application.Storage;

public static class DataRootPolicy
{
    public static DataRootAction Decide(DataRootFacts facts)
    {
        if (!facts.Exists)
            return new CreateDataRoot();
        if (facts.IsReparsePoint)
            return new RejectDataRoot(DataRootDefect.ReparsePoint);
        if (!facts.IsDirectory)
            return new RejectDataRoot(DataRootDefect.NotDirectory);
        if (!facts.OwnerIsTrusted)
            return new RejectDataRoot(DataRootDefect.ForeignOwner);
        if (!facts.HasProtectedAcl)
            return new RejectDataRoot(DataRootDefect.PermissionsChanged);

        return new UseDataRoot();
    }
}
