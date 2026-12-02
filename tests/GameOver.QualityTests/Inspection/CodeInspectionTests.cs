namespace GameOver.QualityTests.Inspection;

/// <summary>
/// Runs the pinned JetBrains <c>inspectcode</c> tool on the whole solution and fails on any warning or error
/// (docs/architecture/decisions/0015-code-inspection.md). Slow (about two minutes): this project is not part of
/// <c>linux.slnf</c>, <c>server.slnf</c>, or <c>windows.slnf</c>; run it explicitly.
/// </summary>
[TestFixture]
public class CodeInspectionTests
{
    private const string SolutionFile = "GameOver.slnx";
    private const int TimeoutMilliseconds = 20 * 60 * 1000;

    [Test]
    [CancelAfter(TimeoutMilliseconds)]
    public async Task Solution_HasNoWarningsOrErrors(CancellationToken cancellationToken)
    {
        // Arrange
        var root = FindRepositoryRoot();
        var report = Path.Combine(Path.GetTempPath(), $"gameover-inspection-{Guid.NewGuid():N}.sarif");

        try
        {
            await Succeed("dotnet", ["tool", "restore"], root, cancellationToken);
            await Succeed(
                "dotnet",
                ["build", SolutionFile, "--nologo", "--verbosity", "quiet"],
                root,
                cancellationToken
            );
            var sdkVersion = await Succeed("dotnet", ["--version"], root, cancellationToken);
            var msBuild = SdkToolset.MsBuildPath(
                sdkVersion,
                await Succeed("dotnet", ["--list-sdks"], root, cancellationToken)
            );

            // Act
            await Succeed(
                "dotnet",
                [
                    "jb",
                    "inspectcode",
                    SolutionFile,
                    $"--output={report}",
                    "--format=Sarif",
                    "--severity=WARNING",
                    "--no-build",
                    "--verbosity=ERROR",
                    $"--toolset-path={msBuild}",
                    $"--dotnetcoresdk={sdkVersion.Trim()}",
                ],
                root,
                cancellationToken
            );
            var findings = SarifReader.ReadWarningsAndErrors(await File.ReadAllTextAsync(report, cancellationToken));

            // Assert
            findings.Count.ShouldBe(0, Describe(findings));
        }
        finally
        {
            File.Delete(report);
        }
    }

    // Returns the last output lines; enough for the short outputs of dotnet --version and --list-sdks.
    private static async Task<string> Succeed(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken
    )
    {
        var result = await ToolProcess.Run(fileName, arguments, workingDirectory, cancellationToken);
        result.ExitCode.ShouldBe(
            0,
            $"'{fileName} {string.Join(' ', arguments)}' failed. Last output lines:{Environment.NewLine}{result.OutputTail}"
        );
        return result.OutputTail;
    }

    private static string Describe(IReadOnlyList<InspectionFinding> findings) =>
        $"{findings.Count} inspection finding(s) at warning level or above:{Environment.NewLine}"
        + string.Join(
            Environment.NewLine,
            findings
                .OrderBy(finding => finding.Level, StringComparer.Ordinal)
                .ThenBy(finding => finding.RuleId, StringComparer.Ordinal)
                .ThenBy(finding => finding.Path, StringComparer.Ordinal)
        );

    private static string FindRepositoryRoot()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFile)))
                return directory.FullName;
        }

        throw new InvalidOperationException($"{SolutionFile} was not found above {AppContext.BaseDirectory}.");
    }
}
