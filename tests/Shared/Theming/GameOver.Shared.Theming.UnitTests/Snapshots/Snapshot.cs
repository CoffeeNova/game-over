using System.Text;

namespace GameOver.Shared.Theming.UnitTests.Snapshots;

/// <summary>
/// Compares generated text with a committed expected file byte for byte (UTF-8 without BOM).
/// Run the tests with UPDATE_SNAPSHOTS=1 to rewrite the expected files after an intended change, then review the diff.
/// </summary>
internal static class Snapshot
{
    private const string UpdateVariable = "UPDATE_SNAPSHOTS";

    public static void Match(string actual, string repositoryRelativePath)
    {
        var path = RepositoryPaths.Combine(repositoryRelativePath);
        var actualBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(actual);
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, actualBytes);
            return;
        }

        File.Exists(path)
            .ShouldBeTrue(
                $"Snapshot {repositoryRelativePath} is missing. Run the tests with {UpdateVariable}=1, then review it."
            );
        var expectedBytes = File.ReadAllBytes(path);
        var hint =
            $"Snapshot {repositoryRelativePath} differs. If the change is intended, run the tests with {UpdateVariable}=1.";
        actual.ShouldBe(Encoding.UTF8.GetString(expectedBytes), hint);
        actualBytes.ShouldBe(expectedBytes, hint);
    }
}
