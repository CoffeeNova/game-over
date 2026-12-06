using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using GameOver.ArchitectureTests.Graph;
using Assembly = System.Reflection.Assembly;

namespace GameOver.ArchitectureTests.Code;

/// <summary>The real server assemblies, found through the project graph so no list of modules is kept here.</summary>
public static class ServerArchitecture
{
    private static readonly Lazy<Architecture> _instance = new(Load);

    public static Architecture Instance => _instance.Value;

    private static Architecture Load()
    {
        var assemblies = RealGraph
            .Value.Projects.Values.Where(project =>
                project.Kind is HostKind or BuildingBlockKind or ModuleLayerKind or SharedKind { Name: "Contracts" }
            )
            .Select(project => Assembly.Load(project.Name))
            .ToArray();

        return new ArchLoader().LoadAssemblies(assemblies).Build();
    }
}
