using NetWorth.Lib;

namespace NetWorth.App;

/// <summary>The one setting kept between starts.</summary>
internal static class LanguageFile
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetWorth");

    private static readonly string FilePath = Path.Combine(Folder, "language.txt");

    public static string? Read() => File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;

    public static void Write(Language language)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, language.ToString());
    }
}
