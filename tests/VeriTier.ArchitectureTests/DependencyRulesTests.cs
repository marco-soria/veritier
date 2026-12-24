using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace VeriTier.ArchitectureTests;

/// <summary>
/// The dependency rules of AGENTS.md, read from the assemblies and from the project files: the compiler drops references
/// nothing uses, so an assembly alone can hide a forbidden one.
/// </summary>
public sealed class DependencyRulesTests
{
    private const string Domain = "VeriTier.Domain";
    private const string Application = "VeriTier.Application";
    private const string Api = "VeriTier.Api";
    private const string Persistence = "VeriTier.Adapters.Persistence";
    private const string ScreeningLists = "VeriTier.Adapters.ScreeningLists";
    private const string DemoData = "VeriTier.Adapters.DemoData";
    private const string AppHost = "VeriTier.AppHost";

    private static readonly string[] _persistencePackages = ["Microsoft.EntityFrameworkCore", "Npgsql", "EFCore."];

    // The AppHost is an orchestration project that no code references, so only its project file is checked.
    private static readonly string[] _assemblies = [Domain, Application, Api, Persistence, ScreeningLists, DemoData];

    public static TheoryData<string> Assemblies => [.. _assemblies];

    public static TheoryData<string> Projects => [.. _assemblies, AppHost];

    public static TheoryData<string> Adapters => [.. _assemblies.Where(name => name.StartsWith("VeriTier.Adapters.", StringComparison.Ordinal))];

    [Fact]
    public void Projects_OnDisk_AreAllListedHere()
    {
        var onDisk = Directory.GetDirectories(BackendPath()).Select(Path.GetFileName).Order(StringComparer.Ordinal);

        Assert.Equal(_assemblies.Append(AppHost).Order(StringComparer.Ordinal), onDisk);
    }

    [Theory]
    [MemberData(nameof(Assemblies))]
    public void Assembly_Listed_HasTypes(string name) =>
        Assert.Contains(
            Assembly.Load(name).GetTypes(),
            type => type.Namespace?.StartsWith("VeriTier", StringComparison.Ordinal) == true);

    [Fact]
    public void Domain_References_OnlyTheBaseLibrary()
    {
        Assert.Empty(OutsideBaseLibrary(Domain));
        Assert.Empty(ProjectFile(Domain).References);
    }

    [Fact]
    public void Application_References_OnlyDomainAndNoPackages()
    {
        Assert.Equal([Domain], OutsideBaseLibrary(Application));
        Assert.Equal([Domain], ProjectFile(Application).References);
    }

    [Theory]
    [MemberData(nameof(Adapters))]
    public void Adapter_ReferencesInTheSolution_AreApplicationAndDomainOnly(string name) =>
        Assert.Empty(AllReferences(name)
            .Where(reference => reference.StartsWith("VeriTier.", StringComparison.Ordinal))
            .Except([Application, Domain]));

    [Theory]
    [MemberData(nameof(Projects))]
    public void DemoData_IsReferenced_OnlyByApi(string name) =>
        Assert.Equal(name == Api, ProjectFile(name).References.Contains(DemoData));

    [Fact]
    public void DemoData_References_NoPackages() =>
        Assert.Equal([Application], ProjectFile(DemoData).References);

    [Theory]
    [MemberData(nameof(Projects))]
    public void EntityFrameworkAndNpgsql_AreUsed_OnlyInPersistence(string name)
    {
        var uses = AllReferences(name).Any(reference =>
            _persistencePackages.Any(prefix => reference.StartsWith(prefix, StringComparison.Ordinal)));

        Assert.Equal(name == Persistence, uses);
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void AspNetCore_IsUsed_OnlyInApi(string name)
    {
        var uses = ProjectFile(name).Sdk == "Microsoft.NET.Sdk.Web"
            || AllReferences(name).Any(reference => reference.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));

        Assert.Equal(name == Api, uses);
    }

    /// <summary>Audit entries have no way out, and everything else only this one (ADR-0022). Every way of EF Core and of SQL to delete a row.</summary>
    [Fact]
    public void RowsAreDeleted_OnlyByTheErasure()
    {
        var deletes = new Regex(
            @"\.Remove(Range)?\(\s*(await|database)|(database|context|Set<\w+>\(\)|database\.\w+)\.Remove(Range)?\(|ExecuteDelete|EntityState\.Deleted|DELETE\s+FROM|\bTRUNCATE\s+(?!(ON|fires)\b)|DeleteData",
            RegexOptions.IgnoreCase);
        var separator = Path.DirectorySeparatorChar;
        var files = Directory.GetFiles(BackendPath(), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{separator}obj{separator}", StringComparison.Ordinal))
            .Where(file => deletes.IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName);

        Assert.Equal(["ErasureRepository.cs"], files);
    }

    private static IEnumerable<string> AllReferences(string name) =>
        name == AppHost
            ? ProjectFile(name).References
            : AssemblyReferences(name).Concat(ProjectFile(name).References);

    private static IEnumerable<string> AssemblyReferences(string name) =>
        Assembly.Load(name).GetReferencedAssemblies().Select(reference => reference.Name!);

    private static string[] OutsideBaseLibrary(string name)
    {
        var baseLibrary = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        return [.. AssemblyReferences(name).Where(reference => !File.Exists(Path.Combine(baseLibrary, $"{reference}.dll")))];
    }

    private static (string Sdk, string[] References) ProjectFile(string name)
    {
        var root = XDocument.Load(Path.Combine(BackendPath(), name, $"{name}.csproj")).Root!;
        var references = root.Descendants()
            .Where(element => element.Name.LocalName is "PackageReference" or "ProjectReference" or "FrameworkReference" or "Reference")
            .Select(element => element.Attribute("Include")!.Value)
            .Select(include => include.EndsWith(".csproj", StringComparison.Ordinal)
                ? Path.GetFileNameWithoutExtension(include.Replace('\\', '/'))
                : include);
        return (root.Attribute("Sdk")!.Value, [.. references]);
    }

    private static string BackendPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "VeriTier.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("VeriTier.slnx was not found.");
        }

        return Path.Combine(directory.FullName, "src", "backend");
    }
}
