namespace GameOver.Windows.Application.Server;

// BaseUrl is a string, not a Uri: an empty or malformed value must reach the validator and produce its named message.
public sealed class ServerOptions
{
    public const string SectionName = "Server";

    public string? BaseUrl { get; set; }
}
