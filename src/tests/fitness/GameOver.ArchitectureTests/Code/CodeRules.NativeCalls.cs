using System.Text.RegularExpressions;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

// ADR-0014, Infrastructure calls: native functions are private members of an adapter. DirectInfrastructureCallViolations
// keeps them inside Infrastructure projects; this rule keeps them behind a port there.
public static partial class CodeRules
{
    public static async Task<IReadOnlyList<Violation>> NativeCallViolations(
        string sourceRoot,
        CancellationToken cancellationToken
    ) => NativeCallViolations(await ReadSources(sourceRoot, sourceRoot, cancellationToken));

    public static IReadOnlyList<Violation> NativeCallViolations(IEnumerable<(string Path, string Text)> files) =>
        [
            .. files
                .Where(file => !file.Path.StartsWith(TestsPrefix, StringComparison.Ordinal))
                .Where(file => ExposesNativeCall(CodeText(file.Text)))
                .Select(file => new Violation(
                    file.Path,
                    "declares a native function that is not a private member of an adapter behind a port"
                )),
        ];

    // From the attribute to the end of the method declaration.
    [GeneratedRegex(@"\[\s*([\w.]+\.)?(LibraryImport|DllImport)\b[^;]*;")]
    private static partial Regex NativeImport();

    [GeneratedRegex(@"\bprivate\b")]
    private static partial Regex PrivateModifier();

    [GeneratedRegex(@"\bclass\s+\w+[^{;:]*:[^{;]*\bI[A-Z]\w*")]
    private static partial Regex ClassWithInterface();

    private static bool ExposesNativeCall(string code)
    {
        var imports = NativeImport().Matches(code);
        if (imports.Count == 0)
            return false;

        return !ClassWithInterface().IsMatch(code) || imports.Any(import => !PrivateModifier().IsMatch(import.Value));
    }
}
