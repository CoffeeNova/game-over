namespace GameOver.Windows.Application.Storage;

public interface IDataRootProtection
{
    DataRootProtectionResult Protect(string dataRoot);

    void Remove(string dataRoot);
}

public sealed record DataRootProtectionResult(DataRootOutcome Outcome, bool AsideCleanupFailed);
