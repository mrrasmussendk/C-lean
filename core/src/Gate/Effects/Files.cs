namespace Gate.Effects;

/// <summary>The reader and writer: the only code in the core that touches the file system.</summary>
internal static class Files
{
    /// <summary>The file's text, or empty when there is no such file.</summary>
    public static string Read(string path) =>
        File.Exists(path) ? File.ReadAllText(path) : "";

    public static bool Exists(string path) => File.Exists(path);

    public static byte[] ReadBytes(string path) => File.ReadAllBytes(path);

    public static void WriteBytes(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);

    public static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(to)) ?? ".");
        File.Copy(from, to, true);
    }

    public static void Remove(string path) => File.Delete(path);

    public static string Absolute(string path) => Path.GetFullPath(path);

    public static void Append(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        File.AppendAllText(path, text);
    }

    /// <summary>The files directly in a directory, in name order; none when there is no such directory.</summary>
    public static IReadOnlyList<string> In(string directory) =>
        Directory.Exists(directory) ? Directory.GetFiles(directory).Order(StringComparer.Ordinal).ToList() : [];

    public static int Count(string directory) =>
        Directory.Exists(directory) ? Directory.GetFiles(directory).Length : 0;

    /// <summary>Walk only included directories. Treat links as leaf entries, never follow them.</summary>
    public static IEnumerable<string> ProjectPaths(string root, Func<string, bool> include)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var directory))
        {
            foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                var path = Path.GetRelativePath(root, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');
                if (!include(path))
                {
                    continue;
                }

                if (entry is DirectoryInfo && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    pending.Push(entry.FullName);
                    continue;
                }

                yield return path;
            }
        }
    }

    /// <summary>The path relative to the root, forward slashes, whether it was given absolute or relative.</summary>
    public static string Relative(string root, string path) =>
        Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path, Path.GetFullPath(root))).Replace('\\', '/');

    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        File.WriteAllText(path, text);
    }

    /// <summary>Root-relative paths, forward slashes, of every file under the root, without tool and build directories.</summary>
    public static IReadOnlyList<string> Tree(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(path => !Skipped.Any(skipped => $"/{path}".Contains($"/{skipped}/")))
            .Order()
            .ToList();

    public static void RemoveDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
    }

    private static readonly IReadOnlyList<string> Skipped = [".git", ".gate", "node_modules", "bin", "obj", "dist", "__pycache__"];
}
