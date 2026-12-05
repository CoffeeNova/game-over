using GameOver.Shared.Theming.Cli;

namespace GameOver.Shared.Theming;

internal static class Program
{
    public static int Main(string[] args) => GeneratorCommand.Run(args, Console.Error);
}
