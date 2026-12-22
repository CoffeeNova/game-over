using System.Diagnostics;

namespace GameOver.Windows.Application.Storage;

public static class DataRootOutcomeText
{
    extension(DataRootOutcome outcome)
    {
        public string Describe() =>
            outcome switch
            {
                DataRootCreated => "created",
                DataRootRecreated recreated => $"recreated ({recreated.Reason.Describe()})",
                DataRootRepaired => "repaired",
                DataRootForeignEntriesRemoved => "repaired (foreign entries removed)",
                DataRootUnchanged => "unchanged",
                null => throw new UnreachableException(),
            };
    }

    extension(RecreateReason reason)
    {
        public string Describe() =>
            reason switch
            {
                RecreateReason.ReparsePoint => "reparse point",
                RecreateReason.NotDirectory => "not a directory",
                RecreateReason.ForeignOwner => "foreign owner",
                _ => throw new ArgumentOutOfRangeException(nameof(reason)),
            };
    }
}
