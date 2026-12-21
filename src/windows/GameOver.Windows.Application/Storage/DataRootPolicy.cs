namespace GameOver.Windows.Application.Storage;

public static class DataRootPolicy
{
    public static DataRootAction Decide(DataRootFacts facts)
    {
        if (!facts.Exists)
            return new CreateDataRoot();
        if (facts.IsReparsePoint)
            return new RecreateDataRoot(RecreateReason.ReparsePoint);
        if (!facts.IsDirectory)
            return new RecreateDataRoot(RecreateReason.NotDirectory);
        if (!facts.OwnerIsTrusted)
            return new RecreateDataRoot(RecreateReason.ForeignOwner);

        return new SanitizeDataRoot();
    }
}
