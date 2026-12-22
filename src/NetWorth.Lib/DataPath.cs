namespace NetWorth.Lib;

/// <summary>
/// Keeps data files away from git and out of the folders STACK syncs to the cloud. Call it for every
/// database, backup and import path before that is read or written.
/// </summary>
public static class DataPath
{
    /// <summary>Returns the full path. Throws when it lies inside a git working tree.</summary>
    public static string OutsideGit(string path)
    {
        var full = Path.GetFullPath(path);
        if (GitTreeOf(full) is { } tree)
        {
            throw new KnownErrorException(ErrorKind.InsideGitFolder, $"{full} is inside the git folder {tree}. Data files stay out of git: choose a folder outside it.");
        }

        return full;
    }

    /// <summary>Returns the full path. Throws when it lies inside a folder the STACK client syncs.</summary>
    public static string OutsideStack(string path) => OutsideStack(path, StackSyncFolders());

    internal static string OutsideStack(string path, IEnumerable<string> stackFolders)
    {
        var full = Path.GetFullPath(path);
        var resolved = ResolveLinks(full);
        foreach (var folder in stackFolders)
        {
            if (IsInside(resolved, ResolveLinks(folder)))
            {
                throw new KnownErrorException(ErrorKind.InsideStackFolder, $"{full} is inside the STACK folder {folder}. Data files stay out of STACK: choose a folder outside it.");
            }
        }

        return full;
    }

    private static bool IsInside(string path, string folder) =>
        path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
        && (path.Length == folder.Length || path[folder.Length] is '\\' or '/');

    // The path with every link resolved to its final target, so a junction into a synced folder
    // cannot pass the compare. Walks up like GitTreeOf does.
    private static string ResolveLinks(string path)
    {
        var full = Path.GetFullPath(path);
        for (var current = full; current is not null; current = Path.GetDirectoryName(current))
        {
            var target = new FileInfo(current).LinkTarget is null ? null : File.ResolveLinkTarget(current, returnFinalTarget: true);
            if (target is not null)
            {
                return ResolveLinks(Path.Combine(target.FullName, Path.GetRelativePath(current, full)));
            }
        }

        return full;
    }

    // The STACK client (ownCloud) lists its sync pairs in %APPDATA%/STACK/stack.cfg, one localPath= per pair.
    internal static IEnumerable<string> StackSyncFolders()
    {
        var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "STACK", "stack.cfg");
        return File.Exists(config) ? StackFoldersFromConfig(File.ReadLines(config)) : [];
    }

    internal static IEnumerable<string> StackFoldersFromConfig(IEnumerable<string> lines)
    {
        const string key = "localPath=";
        foreach (var line in lines)
        {
            var index = line.IndexOf(key, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                continue;
            }

            var folder = line[(index + key.Length)..].Trim().TrimEnd('\\', '/');
            if (folder.Length > 0)
            {
                yield return Path.GetFullPath(folder);
            }
        }
    }

    private static string? GitTreeOf(string path)
    {
        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            // A folder in a clone, a file in a worktree.
            if (Path.Exists(Path.Combine(current, ".git")))
            {
                return current;
            }

            // A link or junction leads somewhere else, which may be in a git folder.
            var target = new FileInfo(current).LinkTarget is null ? null : File.ResolveLinkTarget(current, returnFinalTarget: true);
            if (target is not null && GitTreeOf(target.FullName) is { } tree)
            {
                return tree;
            }
        }

        return null;
    }
}
