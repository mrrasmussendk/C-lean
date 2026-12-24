using Gate.Model;

namespace Gate.Contracts;

/// <summary>Check each selected directory independently. A directory exists when it contains a project file.</summary>
internal static class ProjectStructure
{
    private const string RecursiveDirectory = "**/";
    public const string MissingRule = "STRUCTURE.missing";
    public const string UnexpectedRule = "STRUCTURE.unexpected";

    /// <summary>What a change has to answer for: requirements that are not met, and its own files where they do not belong.</summary>
    public static IReadOnlyList<Finding> Of(IReadOnlyList<StructureRule> rules, IReadOnlyList<string> paths, IReadOnlyList<string> changed) =>
        Check(rules, paths).Where(finding => finding.Rule != UnexpectedRule || changed.Contains(finding.Where.File)).ToList();

    public static IReadOnlyList<Finding> Check(IReadOnlyList<StructureRule> rules, IReadOnlyList<string> paths)
    {
        if (rules.Count == 0)
        {
            return [];
        }

        var directories = paths.SelectMany(Ancestors).ToLookup(entry => entry.Directory, entry => entry.File);
        return rules.Where(rule => rule.Severity != Severities.Off).SelectMany(rule => Targets(rule.Path, directories)
                .SelectMany(directory => Inspect(rule, directory, directories[directory].ToList())))
            .Distinct().ToList();
    }

    private static IEnumerable<(string Directory, string File)> Ancestors(string path)
    {
        yield return (".", path);
        for (var index = path.IndexOf('/'); index >= 0; index = path.IndexOf('/', index + 1))
        {
            yield return (path[..index], path[(index + 1)..]);
        }
    }

    // Literal targets keep their requirements even if the whole directory was deleted.
    private static IEnumerable<string> Targets(string path, ILookup<string, string> directories) =>
        path.Contains('*')
            ? directories.Select(group => group.Key).Where(key => key != "." && Glob.Matches(path, key))
            : [path];

    private static IEnumerable<Finding> Inspect(StructureRule rule, string directory, IReadOnlyList<string> files)
    {
        var prefix = directory == "." ? "" : directory + "/";
        var missing = rule.Required.Where(item => !files.Any(file => Glob.Matches(Pattern(item), file)))
            .Select(item => Violation(rule, MissingRule, prefix + item, $"Add a file matching {prefix}{Pattern(item)}."));
        if (rule.AdditionalFiles)
        {
            return missing;
        }

        var permitted = rule.Required.Concat(rule.Allowed).Select(Pattern).ToList();
        var unexpected = files.Where(file => !Glob.MatchesAny(permitted, file))
            .Select(file => Violation(rule, UnexpectedRule, prefix + file, $"Move or rename {prefix}{file}. Permitted patterns under {directory}: {string.Join(", ", permitted.DefaultIfEmpty("(none)"))}."));
        return missing.Concat(unexpected);
    }

    // A final directory glob must consume a directory, even when ** could otherwise match zero.
    private static string Pattern(string entry) =>
        entry == RecursiveDirectory || entry.EndsWith("/" + RecursiveDirectory, StringComparison.Ordinal)
            ? entry[..^RecursiveDirectory.Length] + "*/**"
        : entry.EndsWith('/') ? entry + "**" : entry;

    private static Finding Violation(StructureRule rule, string id, string path, string remedy) =>
        new(id, rule.Severity, new Location(path, 0), $"Structure rule '{rule.Path}' in architecture.yaml. {remedy}")
        {
            Fingerprint = $"{id}|{rule.Path}|{path}",
        };
}
