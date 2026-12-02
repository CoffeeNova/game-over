using ArchUnitNET.Domain;
using ArchUnitNET.Loader;

namespace GameOver.ArchitectureTests.Code;

/// <summary>The fixture types of this test assembly, loaded as an architecture for the same rules the real code goes through.</summary>
public static class FixtureArchitecture
{
    public const string Root = "GameOver.ArchitectureTests.Fixtures";
    public const string QueryFilterRoot = "GameOver.ArchitectureTests.QueryFilterFixtures";
    public const string HandlerRoot = "GameOver.ArchitectureTests.HandlerFixtures";
    public const string AssemblyName = "GameOver.ArchitectureTests";
    public const string HostAssemblyName = AssemblyName;

    private static readonly Lazy<Architecture> _instance = new(() =>
        new ArchLoader().LoadAssemblies(typeof(FixtureArchitecture).Assembly).Build()
    );

    public static Architecture Instance => _instance.Value;
}
