using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The app opens no network connection: no network code of its own, and no unchecked package.</summary>
public class OfflineTests
{
    private static readonly string[] NetworkNamespaces = ["System.Net", "Windows.Networking", "Windows.Web"];

    // Native libraries the app's own code may call. None of these reaches the network.
    private static readonly string[] NativeLibraries = ["wer.dll"];

    // Every package the shipped app holds. Check a new one for network code before adding it here.
    // Socket code sits in Avalonia (the designer preview), Avalonia.Remote.Protocol (the same),
    // Avalonia.FreeDesktop.AtSpi and Tmds.DBus.Protocol (local Linux services). The app uses none
    // of it on Windows. No package refers to System.Net.Http.
    private static readonly HashSet<string> Packages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Avalonia",
        "Avalonia.Angle.Windows.Natives",
        "Avalonia.BuildServices",
        "Avalonia.Desktop",
        "Avalonia.FreeDesktop",
        "Avalonia.FreeDesktop.AtSpi",
        "Avalonia.HarfBuzz",
        "Avalonia.Native",
        "Avalonia.Remote.Protocol",
        "Avalonia.Skia",
        "Avalonia.Themes.Fluent",
        "Avalonia.Win32",
        "Avalonia.X11",
        "HarfBuzzSharp",
        "HarfBuzzSharp.NativeAssets.Linux",
        "HarfBuzzSharp.NativeAssets.macOS",
        "HarfBuzzSharp.NativeAssets.WebAssembly",
        "HarfBuzzSharp.NativeAssets.Win32",
        "MicroCom.Runtime",
        "SkiaSharp",
        "SkiaSharp.NativeAssets.Linux",
        "SkiaSharp.NativeAssets.macOS",
        "SkiaSharp.NativeAssets.WebAssembly",
        "SkiaSharp.NativeAssets.Win32",
        "Tmds.DBus.Protocol",
    };

    public static TheoryData<string> AppAssemblies() => [typeof(App.App).Assembly.Location, typeof(Language).Assembly.Location];

    [Theory]
    [MemberData(nameof(AppAssemblies))]
    public void AppCode_RefersToNoNetworkApi(string assembly)
    {
        var (namespaces, libraries) = ReferencesOf(assembly);

        Assert.NotEmpty(namespaces);
        Assert.DoesNotContain(namespaces, IsNetwork);
        Assert.Empty(libraries.Except(NativeLibraries, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void ReferencesOf_AssemblyWithNetworkCode_FindsIt()
    {
        var (namespaces, _) = ReferencesOf(typeof(HttpClient).Assembly.Location);

        Assert.Contains(namespaces, IsNetwork);
    }

    [Fact]
    public void ShippedPackages_AreAllOnTheCheckedList()
    {
        var sources = Path.Combine(RepositoryRoot(), "src");
        var lockFiles = Directory.GetFiles(sources, "packages.lock.json", SearchOption.AllDirectories);

        var used = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in lockFiles)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var framework in json.RootElement.GetProperty("dependencies").EnumerateObject())
            {
                foreach (var package in framework.Value.EnumerateObject().Where(p => p.Value.GetProperty("type").GetString() != "Project"))
                {
                    used.Add(package.Name);
                }
            }
        }

        Assert.NotEmpty(used);
        Assert.Empty(used.Except(Packages, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Build_HasNoAvaloniaTelemetryTarget()
    {
        // NuGet writes here which build files of which packages a project imports.
        var imports = Directory.GetFiles(RepositoryRoot(), "*.nuget.g.targets", SearchOption.AllDirectories);

        Assert.NotEmpty(imports);
        Assert.All(imports, file => Assert.DoesNotContain("avalonia.buildservices", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsNetwork(string name) =>
        NetworkNamespaces.Any(network => name == network || name.StartsWith(network + ".", StringComparison.Ordinal));

    private static (List<string> Namespaces, List<string> Libraries) ReferencesOf(string assembly)
    {
        using var file = new PEReader(File.OpenRead(assembly));
        var metadata = file.GetMetadataReader();

        // Types the assembly uses from others, plus those it forwards or defines itself.
        var namespaces = metadata.TypeReferences
            .Select(handle => metadata.GetString(metadata.GetTypeReference(handle).Namespace))
            .Concat(metadata.TypeDefinitions.Select(handle => metadata.GetString(metadata.GetTypeDefinition(handle).Namespace)))
            .Distinct()
            .ToList();
        var libraries = Enumerable.Range(1, metadata.GetTableRowCount(TableIndex.ModuleRef))
            .Select(row => metadata.GetString(metadata.GetModuleReference(MetadataTokens.ModuleReferenceHandle(row)).Name))
            .ToList();

        return (namespaces, libraries);
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "NetWorth.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("No NetWorth.slnx above " + AppContext.BaseDirectory);
    }
}
