using System.Text;

namespace GameOver.Shared.Theming.UnitTests.Snapshots;

/// <summary>
/// Compares generated text with a committed expected file byte for byte (UTF-8 without BOM).
/// Run the tests with UPDATE_SNAPSHOTS=1 to rewrite the expected files after an intended change, then review the diff.
/// </summary>
internal static class Snapshot
{
    private const string UpdateVariable = "UPDATE_SNAPSHOTS";

    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static void Match(string actual, string repositoryRelativePath)
    {
        var path = RepositoryPaths.Combine(repositoryRelativePath);
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, _utf8.GetBytes(actual));
            return;
        }

        ShouldMatchFile(actual, path, repositoryRelativePath);
    }

    private static void ShouldMatchFile(string actual, string path, string repositoryRelativePath)
    {
        File.Exists(path)
            .ShouldBeTrue(
                $"Snapshot {repositoryRelativePath} is missing. Run the tests with {UpdateVariable}=1, then review it."
            );
        var expectedBytes = File.ReadAllBytes(path);
        var hint =
            $"Snapshot {repositoryRelativePath} differs. If the change is intended, run the tests with {UpdateVariable}=1.";
        actual.ShouldBe(Encoding.UTF8.GetString(expectedBytes), hint);
        _utf8.GetBytes(actual).ShouldBe(expectedBytes, hint);
    }
}
