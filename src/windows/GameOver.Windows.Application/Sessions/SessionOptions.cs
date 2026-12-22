namespace GameOver.Windows.Application.Sessions;

public sealed class SessionOptions
{
    public const string SectionName = "Sessions";

    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromSeconds(30);
}
