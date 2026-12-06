using System.Text.Json;

namespace GameOver.QualityTests.Inspection;

public static class SarifReader
{
    public static IReadOnlyList<InspectionFinding> ReadWarningsAndErrors(string sarifJson)
    {
        using var document = JsonDocument.Parse(sarifJson);

        var hasRuns =
            document.RootElement.TryGetProperty("runs", out var runs)
            && runs.ValueKind == JsonValueKind.Array
            && runs.GetArrayLength() > 0;
        if (!hasRuns)
            throw new InvalidDataException("The SARIF report contains no runs, so the inspection did not complete.");

        List<InspectionFinding> findings = [];
        foreach (var run in runs.EnumerateArray())
        {
            if (!run.TryGetProperty("results", out var results))
                continue;

            foreach (var result in results.EnumerateArray())
            {
                var level = result.GetProperty("level").GetString() ?? string.Empty;
                if (level is not ("warning" or "error"))
                    continue;

                findings.Add(ToFinding(result, level));
            }
        }

        return findings;
    }

    private static InspectionFinding ToFinding(JsonElement result, string level)
    {
        var ruleId = result.GetProperty("ruleId").GetString() ?? string.Empty;
        var message = result.GetProperty("message").GetProperty("text").GetString() ?? string.Empty;
        var path = string.Empty;
        var line = 0;

        if (result.TryGetProperty("locations", out var locations) && locations.GetArrayLength() > 0)
        {
            var physical = locations[0].GetProperty("physicalLocation");
            path = physical.GetProperty("artifactLocation").GetProperty("uri").GetString() ?? string.Empty;
            if (physical.TryGetProperty("region", out var region) && region.TryGetProperty("startLine", out var start))
                line = start.GetInt32();
        }

        return new InspectionFinding(ruleId, level, path, line, message);
    }
}
