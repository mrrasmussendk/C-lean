using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>What `c-lean run` reads from the repository and remembers between two runs of one change.</summary>
internal static class RunFiles
{
    private static string Path(string root, ChangeRecord record) =>
        System.IO.Path.Combine(root, Layout.Run(record.Id));

    public static void Save(string root, ChangeRecord record, RunState state) =>
        Files.Write(Path(root, record), RunText.Text(state));

    /// <summary>An earlier run of this very record, or null. An edited record is another task.</summary>
    public static RunState? Earlier(string root, ChangeRecord record) =>
        RunText.State(Files.Read(Path(root, record))) is { } state && state.Digest == C1ChangeRecord.Digest(record) ? state : null;

    /// <summary>The state before the work: every check is run once, and the files that must stay as they are get recorded.</summary>
    public static RunState Begin(string root, ChangeRecord record, EarlierWork earlier)
    {
        var before = record.Acceptance.Where(check => check.IsTest).Concat(earlier.Checks)
            .ToDictionary(check => check.Id, check => AcceptanceFiles.Execute(root, check).ExitCode);
        var tracked = Tracked(root);
        var policy = InputReader.Config(root).Protected;
        var held = tracked.Where(path => Glob.MatchesAny(policy, path) && !Glob.MatchesAny(record.DeclaredTests, path));
        return new RunState(C1ChangeRecord.Digest(record), Contents(root, [.. CheckFiles(root, record), .. earlier.Files, .. held]), before);
    }

    /// <summary>The record and the files its checks consist of.</summary>
    public static IReadOnlyList<string> CheckFiles(string root, ChangeRecord record) =>
        [Layout.Record(record.Id), .. RunRules.CheckFiles(record, Tracked(root))];

    /// <summary>
    /// What the committed records of other changes check, and the files those checks consist of. A file the present
    /// change declares as a test it modifies is left to the agent, as with the change's own checks.
    /// </summary>
    public static EarlierWork EarlierWork(string root, ChangeRecord record)
    {
        var tracked = Tracked(root);
        var paths = tracked.Where(path => Layout.IsRecord(path) && path != Layout.Record(record.Id)).ToList();
        var records = paths.Select(path => Documents.Read(System.IO.Path.Combine(root, path), text => ChangeText.Record(path, text))).ToList();
        var files = records.SelectMany(other => RunRules.CheckFiles(other with { DeclaredTests = record.DeclaredTests }, tracked)).Concat(paths);
        return new EarlierWork(records, EarlierChecks.Standing(record, records), files.Distinct().ToList());
    }

    /// <summary>The files that no longer have the content they had when the run began.</summary>
    public static IReadOnlyList<string> Changed(string root, RunState state)
    {
        var now = Contents(root, state.Fixed.Keys.ToList());
        return state.Fixed.Where(file => now[file.Key] != file.Value).Select(file => file.Key).ToList();
    }

    /// <summary>Every file that differs from the last commit, with its content now.</summary>
    public static IReadOnlyDictionary<string, string> Loose(string root)
    {
        var changed = GitChange.Git(root, ["diff", "--name-only", "--no-renames", "--relative", "-z", "HEAD"]);
        var added = GitChange.Git(root, ["ls-files", "--others", "--exclude-standard", "-z"]);
        return Contents(root, (changed + added).Split('\0', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Those of the paths that differ from the last commit or were never committed.</summary>
    public static IReadOnlyList<string> Uncommitted(string root, IReadOnlyList<string> paths) =>
        paths.Where(path => GitChange.Git(root, ["status", "--porcelain", "--untracked-files=all", "--", path]).Length > 0).ToList();

    public static IReadOnlyList<string> Tracked(string root) =>
        GitChange.Git(root, ["ls-files", "-z"]).Split('\0', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The content of each file as git's name for it; empty for a file that is not there.</summary>
    private static IReadOnlyDictionary<string, string> Contents(string root, IReadOnlyList<string> paths)
    {
        var there = paths.Distinct().Where(path => Files.Exists(System.IO.Path.Combine(root, path))).ToList();
        var names = there.Count == 0 ? [] : GitChange.Git(root, ["hash-object", "--", .. there]).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var found = there.Zip(names).ToDictionary(pair => pair.First, pair => pair.Second);
        return paths.Distinct().ToDictionary(path => path, path => found.GetValueOrDefault(path, ""));
    }
}
