namespace GameOver.Windows.Application.Storage;

public enum DataRootDefect
{
    NotDirectory,
    ReparsePoint,
    ForeignOwner,
    PermissionsChanged,
}

public static class DataRootDefectText
{
    extension(DataRootDefect defect)
    {
        public string Describe() =>
            defect switch
            {
                DataRootDefect.NotDirectory => "not a directory",
                DataRootDefect.ReparsePoint => "reparse point",
                DataRootDefect.ForeignOwner => "foreign owner",
                DataRootDefect.PermissionsChanged => "permissions changed",
                _ => throw new ArgumentOutOfRangeException(nameof(defect)),
            };
    }
}
