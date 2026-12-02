namespace GameOver.QualityTests.Inspection;

/// <summary>
/// Finds the MSBuild of the .NET SDK that <c>global.json</c> selects. Without it, <c>inspectcode</c> picks the newest
/// MSBuild it finds, which on a machine with Visual Studio is the Visual Studio one; that MSBuild may not load projects
/// of a newer SDK (MSB4236), and the tool then inspects nothing.
/// </summary>
internal static class SdkToolset
{
    /// <param name="sdkVersion">Output of <c>dotnet --version</c> in the repository root.</param>
    /// <param name="listSdksOutput">Output of <c>dotnet --list-sdks</c>: lines like <c>11.0.100 [C:\dotnet\sdk]</c>.</param>
    public static string MsBuildPath(string sdkVersion, string listSdksOutput)
    {
        var version = sdkVersion.Trim();
        var prefix = $"{version} [";
        var line = listSdksOutput
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(line => line.StartsWith(prefix, StringComparison.Ordinal) && line.EndsWith(']'))
            ?? throw new InvalidOperationException($"SDK {version} is not listed by 'dotnet --list-sdks'.");

        return Path.Combine(line[prefix.Length..^1], version, "MSBuild.dll");
    }
}
