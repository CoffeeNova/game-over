namespace GameOver.Windows.Application.Agents;

public sealed record AgentExecutable(string Path)
{
    // Not System.IO.Path: on Linux, where the unit tests also run, it does not split a Windows path.
    public string ProcessName => Path[(Path.LastIndexOf('\\') + 1)..Path.LastIndexOf('.')];
}
