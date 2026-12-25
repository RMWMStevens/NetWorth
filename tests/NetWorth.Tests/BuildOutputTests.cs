using System.Runtime.InteropServices;

namespace NetWorth.Tests;

/// <summary>A fresh build copies native libraries only for the system that builds, to spare the SSD.</summary>
public class BuildOutputTests
{
    [Fact]
    public void BuildOutput_HoldsNativeLibrariesForThisSystemOnly_AndNoDebugFiles()
    {
        var runtimes = Path.Combine(AppContext.BaseDirectory, "runtimes");
        var files = Directory.GetFiles(runtimes, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(runtimes, file).Split(Path.DirectorySeparatorChar))
            .ToList();
        var native = files.Where(parts => parts is [_, "native", ..]).ToList();

        // The target in Directory.Build.props removes an item of the SDK. When an SDK renames it, the
        // build copies every system's libraries again and this fails.
        Assert.NotEmpty(native);
        Assert.All(native, parts => Assert.Equal(RuntimeInformation.RuntimeIdentifier, parts[0]));
        Assert.DoesNotContain(files, parts => parts[^1].EndsWith(".pdb", StringComparison.OrdinalIgnoreCase));
    }
}
