namespace GameOver.QualityTests.Inspection;

public sealed record InspectionFinding(string RuleId, string Level, string Path, int Line, string Message)
{
    public override string ToString() => $"{Level} {RuleId} {Path}:{Line} {Message}";
}
