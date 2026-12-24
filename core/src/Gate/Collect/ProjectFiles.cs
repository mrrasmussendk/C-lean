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
        var included = Judged(architecture, Exclusions(root, config));
        var paths = revision.Length == 0 ? Files.ProjectPaths(root, included)
            : GitChange.Git(root, ["ls-tree", "-r", "-z", "--name-only", revision]).Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(included);
        return paths.Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>The project as it would be committed now, without what git ignores.</summary>
    public static IReadOnlyList<string> Working(string root, Config config, Architecture architecture) =>
        GitChange.Present(root).Where(Judged(architecture, Exclusions(root, config))).Order(StringComparer.Ordinal).ToList();

    /// <summary>Whether a layout rule can say something about a path. Ancestors of a rule's directory count, so that a walk reaches it, but unrelated trees such as node_modules do not.</summary>
    private static Func<string, bool> Judged(Architecture architecture, IReadOnlyList<string> excluded)
    {
        var scopes = architecture.Structure.Where(rule => rule.Severity != Severities.Off)
            .Select(rule => rule.Path == "." ? "" : rule.Path.Split('*')[0]).Distinct().ToList();
        return path => path is not (".git" or ".gate") && !path.EndsWith("/.git", StringComparison.Ordinal)
            && !path.StartsWith(".gate/", StringComparison.Ordinal)
            && scopes.Any(scope => path.StartsWith(scope, StringComparison.Ordinal) || scope.StartsWith(path + "/", StringComparison.Ordinal))
            && !Glob.MatchesAny(excluded, path);
    }
}
