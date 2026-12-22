namespace NetWorth.Lib;

/// <summary>
/// Keeps data files away from git. Call it for every database, backup and import path before that is
/// read or written.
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
