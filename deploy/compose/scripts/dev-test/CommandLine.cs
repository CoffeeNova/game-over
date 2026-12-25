using System.Globalization;

internal closed record Invocation;

internal sealed record UpInvocation : Invocation;

internal sealed record CleanupInvocation : Invocation;

internal sealed record StatusInvocation : Invocation;

internal sealed record DownInvocation : Invocation;

internal sealed record ParentInvocation(bool WithFamily) : Invocation;

internal sealed record PairInvocation(int? Parent) : Invocation;

internal sealed record StartPairingInvocation : Invocation;

internal sealed record FinishPairingInvocation(int Device) : Invocation;

internal sealed record BruInvocation(string Request) : Invocation
{
    public int? Parent { get; init; }
    public int? Device { get; init; }
    public string? Collection { get; init; }
    public IReadOnlyList<BrunoVariable> Variables { get; init; } = [];
}

internal sealed record BrunoVariable(string Name, string Value);

internal static class CommandLine
{
    public const string Usage = """
        Usage: dotnet run ../deploy/compose/scripts/dev-test.cs -- <command>

          up                         Start the stack, the database gameover_test, and the API of this checkout.
                                     Run it again to rebuild and restart the API; the data stays.
          parent [--no-family]       Create a verified parent with an account and a family.
          fake-device [--parent <n>] Pair a simulated PC with the family of a parent.
          fake-device --start-only   Only start a pairing and print its code.
          fake-device --finish <n>   Get the token of a PC whose pairing was confirmed.
                                     Simulates a paired PC for server tests. It does not run Windows.
          bru <request> [--parent <n>] [--device <n>] [--var <name>=<value>]... [--collection <folder>]
                                     Run one request of the Bruno collection with valid tokens.
          cleanup                    Run the cleanup job of the API against gameover_test.
          status                     Show the environment, its parents, and its PCs.
          down                       Remove everything these commands created.

        <n> counts from 1 in the order of creation; the default is the last one created.
        """;

    public static Invocation? Parse(string[] args) =>
        args switch
        {
            ["up"] => new UpInvocation(),
            ["cleanup"] => new CleanupInvocation(),
            ["status"] => new StatusInvocation(),
            ["down"] => new DownInvocation(),
            ["parent"] => new ParentInvocation(WithFamily: true),
            ["parent", "--no-family"] => new ParentInvocation(WithFamily: false),
            ["fake-device"] => new PairInvocation(Parent: null),
            ["fake-device", "--parent", var value] when Number(value) is { } parent => new PairInvocation(parent),
            ["fake-device", "--start-only"] => new StartPairingInvocation(),
            ["fake-device", "--finish", var value] when Number(value) is { } device => new FinishPairingInvocation(
                device
            ),
            ["bru", var request, .. var options] when !request.StartsWith('-') => Bru(request, options),
            _ => null,
        };

    private static BruInvocation? Bru(string request, string[] options)
    {
        if (options.Length % 2 != 0)
            return null;

        var invocation = new BruInvocation(request);
        foreach (var option in options.Chunk(2))
        {
            if (With(invocation, option[0], option[1]) is not { } next)
                return null;

            invocation = next;
        }

        return invocation;
    }

    private static BruInvocation? With(BruInvocation current, string option, string value) =>
        option switch
        {
            "--parent" when current.Parent is null && Number(value) is { } parent => current with { Parent = parent },
            "--device" when current.Device is null && Number(value) is { } device => current with { Device = device },
            "--collection" when current.Collection is null && value.Length > 0 => current with { Collection = value },
            "--var" when Variable(value) is { } variable => current with
            {
                Variables = [.. current.Variables, variable],
            },
            _ => null,
        };

    private static int? Number(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : null;

    private static BrunoVariable? Variable(string text)
    {
        var separator = text.IndexOf('=', StringComparison.Ordinal);
        return separator > 0 ? new BrunoVariable(text[..separator], text[(separator + 1)..]) : null;
    }
}
