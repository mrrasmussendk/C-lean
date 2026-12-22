using Gate.Effects;
using Gate.Model;

namespace Gate.Collect;

internal static class ProjectFiles
{
    public static IReadOnlyList<string> Exclusions(string root, Config config)
    {
        var ignored = Files.Read(Path.Combine(root, Layout.Ignore)).Split('\n').Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'));
        return config.Excluded.Concat(ignored).Select(entry => entry.Trim('/'))
            .SelectMany(entry => new[] { entry, $"{entry}/**" }).ToList();
    }

    /// <summary>CI checks the commit, so generated or untracked files cannot satisfy requirements.</summary>
    public static IReadOnlyList<string> Inventory(string root, Config config, Architecture architecture, string revision)
    {
        var scopes = architecture.Structure.Where(rule => rule.Severity != Severities.Off)
            .Select(rule => rule.Path == "." ? "" : rule.Path.Split('*')[0]).Distinct().ToList();
        if (scopes.Count == 0)
        {
            return [];
        }

        var excluded = Exclusions(root, config);
        // Keep ancestors of a scope while walking, but skip unrelated trees such as node_modules.
        bool Included(string path) => path is not (".git" or ".gate") && !path.EndsWith("/.git", StringComparison.Ordinal)
            && !path.StartsWith(".gate/", StringComparison.Ordinal)
            && scopes.Any(scope => path.StartsWith(scope, StringComparison.Ordinal) || scope.StartsWith(path + "/", StringComparison.Ordinal))
            && !Glob.MatchesAny(excluded, path);

        var paths = revision.Length == 0 ? Files.ProjectPaths(root, Included)
            : GitChange.Git(root, ["ls-tree", "-r", "-z", "--name-only", revision]).Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(Included);
        return paths.Order(StringComparer.Ordinal).ToList();
    }
}
