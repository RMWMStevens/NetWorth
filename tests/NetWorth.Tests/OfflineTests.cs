using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using NetWorth.DAL;
using NetWorth.Lib;

namespace NetWorth.Tests;

/// <summary>The app opens no network connection: no network code of its own, and no unchecked package.</summary>
public class OfflineTests
{
    private static readonly string[] NetworkNamespaces = ["System.Net", "Windows.Networking", "Windows.Web"];

    // Native libraries the app's own code may call. None of these reaches the network.
    private static readonly string[] NativeLibraries = ["user32.dll", "wer.dll"];

    // Every package the shipped app holds, with its version. Check a new package or version for
    // network code before adding it here.
    // Socket code sits in Avalonia (the designer preview), Avalonia.Remote.Protocol (the same),
    // Avalonia.FreeDesktop.AtSpi and Tmds.DBus.Protocol (local Linux services). The app uses none
    // of it on Windows. No package refers to System.Net.Http. Microsoft.Data.Sqlite and
    // SQLitePCLRaw/SQLite3MC wrap the local native library, ProtectedData wraps DPAPI. The
    // ILCompiler packages run at publish time on the build PC and are not shipped in the app; a
    // scan of their assemblies found no System.Net reference either (2026-12-22).
    private static readonly HashSet<string> Packages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Avalonia 12.2.2",
        "Avalonia.Angle.Windows.Natives 2.1.27548.20260419",
        "Avalonia.BuildServices 12.0.0",
        "Avalonia.Desktop 12.2.2",
        "Avalonia.FreeDesktop 12.2.2",
        "Avalonia.FreeDesktop.AtSpi 12.2.2",
        "Avalonia.HarfBuzz 12.2.2",
        "Avalonia.Native 12.2.2",
        "Avalonia.Remote.Protocol 12.2.2",
        "Avalonia.Skia 12.2.2",
        "Avalonia.Themes.Fluent 12.2.2",
        "Avalonia.Win32 12.2.2",
        "Avalonia.X11 12.2.2",
        "HarfBuzzSharp 8.3.1.3",
        "HarfBuzzSharp.NativeAssets.Linux 8.3.1.3",
        "HarfBuzzSharp.NativeAssets.macOS 8.3.1.3",
        "HarfBuzzSharp.NativeAssets.WebAssembly 8.3.1.3",
        "HarfBuzzSharp.NativeAssets.Win32 8.3.1.3",
        "MicroCom.Runtime 0.11.7",
        "Microsoft.Data.Sqlite.Core 10.0.16",
        "Microsoft.DotNet.ILCompiler 10.0.16",
        "Microsoft.NET.ILLink.Tasks 10.0.16",
        "runtime.win-x64.Microsoft.DotNet.ILCompiler 10.0.16",
        "SkiaSharp 3.119.4",
        "SkiaSharp.NativeAssets.Linux 3.119.4",
        "SkiaSharp.NativeAssets.macOS 3.119.4",
        "SkiaSharp.NativeAssets.WebAssembly 3.119.4",
        "SkiaSharp.NativeAssets.Win32 3.119.4",
        "SQLite3MC.PCLRaw.bundle 2.8.0",
        "SQLite3MC.PCLRaw.lib 2.8.0",
        "SQLite3MC.PCLRaw.provider 2.8.0",
        "SQLitePCLRaw.core 3.0.2",
        "System.Security.Cryptography.ProtectedData 10.0.16",
        "Tmds.DBus.Protocol 0.94.1",
    };

    public static TheoryData<string> AppAssemblies() =>
        [typeof(App.App).Assembly.Location, typeof(Language).Assembly.Location, typeof(Vault).Assembly.Location];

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
                    used.Add($"{package.Name} {package.Value.GetProperty("resolved").GetString()}");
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

    internal static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "NetWorth.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("No NetWorth.slnx above " + AppContext.BaseDirectory);
    }
}
