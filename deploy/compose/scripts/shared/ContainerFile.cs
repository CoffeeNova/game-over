internal static class ContainerFile
{
    public static async Task<string> Read(string container, string path, CancellationToken cancellationToken)
    {
        var file = Path.GetTempFileName();
        try
        {
            await Command.Run("docker", ["cp", $"{container}:{path}", file], cancellationToken);
            var text = await File.ReadAllTextAsync(file, cancellationToken);
            return text.Trim();
        }
        finally
        {
            File.Delete(file);
        }
    }
}
