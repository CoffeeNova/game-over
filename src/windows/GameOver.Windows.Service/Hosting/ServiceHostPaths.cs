using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.Service.Hosting;

// Not configurable: docs/architecture/overview.md, section 6.5.
internal sealed record ServiceHostPaths(string DataRoot, string ContentRoot, string AgentExecutable)
{
    public static ServiceHostPaths ForMachine(IKnownFolders folders) =>
        new(
            Path.Combine(folders.ProgramFiles, "GameOver", "data"),
            AppContext.BaseDirectory,
            Path.Combine(folders.ProgramFiles, "GameOver", "agent", "GameOver.Windows.Agent.exe")
        );
}
