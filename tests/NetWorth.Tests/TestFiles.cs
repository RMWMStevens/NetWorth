namespace NetWorth.Tests;

/// <summary>The made-up CSV files in the repository, read as bytes so the encoding stays exact.</summary>
internal static class TestFiles
{
    public static string PathOf(string name) => Path.Combine(OfflineTests.RepositoryRoot(), "tests", "NetWorth.Tests", "TestData", name);

    public static byte[] BytesOf(string name) => File.ReadAllBytes(PathOf(name));
}
