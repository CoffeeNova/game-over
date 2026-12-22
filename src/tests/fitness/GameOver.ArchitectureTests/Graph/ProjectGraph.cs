using System.Xml.Linq;

namespace GameOver.ArchitectureTests.Graph;

/// <summary>
/// The production projects under the source root (the folder with <c>GameOver.slnx</c>), read from their
/// <c>.csproj</c> files. Test projects under <c>tests/</c> are not part of the graph. Item conditions are ignored, so
/// a conditional reference counts as unconditional.
/// </summary>
public sealed class ProjectGraph
{
    private const string SolutionFile = "GameOver.slnx";
    private const string TestsFolder = "tests";

    private ProjectGraph(IReadOnlyDictionary<string, ProjectInfo> projects)
    {
        Projects = projects;
    }

    public IReadOnlyDictionary<string, ProjectInfo> Projects { get; }

    public ProjectInfo this[string name] => Projects[name];

    public static string FindSourceRoot()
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

    // A path relative to the source root, with '/' segments.
    public static bool IsBuildOutput(string relativePath) =>
        relativePath.Split('/').Any(segment => segment is "bin" or "obj");

    // MSBuild accepts a ';' separated list in Include.
    internal static string[] IncludedNames(XElement element) =>
        (element.Attribute("Include")?.Value ?? string.Empty).Split(
            ';',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );

    public static ProjectGraph Load(string sourceRoot)
    {
        var defaultFrameworks = ReadDefaultTargetFrameworks(sourceRoot);
        var projects = new Dictionary<string, ProjectInfo>();
        foreach (var file in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
        {
            var directory = Path.GetRelativePath(sourceRoot, Path.GetDirectoryName(file)!).Replace('\\', '/');
            if (directory.Split('/')[0] == TestsFolder || IsBuildOutput(directory))
                continue;

            var project = ReadProject(file, directory, defaultFrameworks);
            projects.Add(project.Name, project);
        }

        return new ProjectGraph(projects);
    }

    public IReadOnlySet<string> ReferenceClosure(string name)
    {
        HashSet<string> closure = [];
        Stack<string> pending = new([name]);
        while (pending.TryPop(out var current))
        {
            if (!Projects.TryGetValue(current, out var project))
                continue;

            foreach (var reference in project.ProjectReferences)
            {
                if (closure.Add(reference))
                    pending.Push(reference);
            }
        }

        closure.Remove(name);
        return closure;
    }

    public IReadOnlyList<Violation> Unclassified() =>
        [
            .. Projects
                .Values.Select(project => (project, kind: project.Kind as UnknownKind))
                .Where(entry => entry.kind is not null)
                .Select(entry => new Violation(entry.project.Name, entry.kind!.Reason)),
        ];

    public ProjectGraph WithProject(ProjectInfo project) =>
        new(new Dictionary<string, ProjectInfo>(Projects) { [project.Name] = project });

    public ProjectGraph WithReference(string from, string to) =>
        WithProject(this[from] with { ProjectReferences = [.. this[from].ProjectReferences, to] });

    public ProjectGraph WithPackage(string project, string package) =>
        WithProject(this[project] with { PackageReferences = [.. this[project].PackageReferences, package] });

    public ProjectGraph WithFrameworkReference(string project, string framework) =>
        WithProject(this[project] with { FrameworkReferences = [.. this[project].FrameworkReferences, framework] });

    public ProjectGraph WithTargetFramework(string project, string targetFramework) =>
        WithProject(this[project] with { TargetFrameworks = new HashSet<string> { targetFramework } });

    private static HashSet<string> ReadDefaultTargetFrameworks(string sourceRoot)
    {
        var props = Path.Combine(sourceRoot, "Directory.Build.props");
        return File.Exists(props) ? ReadTargetFrameworks(XDocument.Load(props)) : [];
    }

    private static HashSet<string> ReadTargetFrameworks(XDocument document) =>
        [
            .. document
                .Descendants()
                .Where(element => element.Name.LocalName is "TargetFramework" or "TargetFrameworks")
                .SelectMany(element =>
                    element.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                ),
        ];

    private static ProjectInfo ReadProject(string file, string directory, HashSet<string> defaultFrameworks)
    {
        var document = XDocument.Load(file);
        var name = Path.GetFileNameWithoutExtension(file);
        var frameworks = ReadTargetFrameworks(document);

        return new ProjectInfo(
            name,
            directory,
            ProjectClassifier.Classify(directory, name),
            frameworks.Count > 0 ? frameworks : defaultFrameworks,
            [
                .. Includes(document, "ProjectReference")
                    .Select(path => Path.GetFileNameWithoutExtension(path.Replace('\\', '/'))),
            ],
            [.. Includes(document, "PackageReference")],
            [.. Includes(document, "FrameworkReference")]
        );
    }

    private static IEnumerable<string> Includes(XDocument document, string elementName) =>
        document.Descendants().Where(element => element.Name.LocalName == elementName).SelectMany(IncludedNames);
}
