using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>What the hooks read from the branch, and what they remember between two events of one agent.</summary>
internal static class HookFiles
{
    private const string Yaml = ".yaml";

    /// <summary>The conflicts filed on this branch. One that cannot be read excuses nothing.</summary>
    public static IReadOnlyList<Conflict> Conflicts(string root) =>
        Files.Count(Path.Combine(root, Layout.Conflicts)) == 0 ? []
            : GitChange.Touched(root).Where(path => path.StartsWith(C6Hardening.ConflictDirectory) && path.EndsWith(Yaml))
                .Select(path => Conflict(Path.Combine(root, path))).ToList();

    private static Conflict Conflict(string path)
    {
        try
        {
            return Documents.Read(path, ConflictText.Conflict);
        }
        catch (GateFailure)
        {
            return new Conflict("", "");
        }
    }

    /// <summary>The change records written on this branch.</summary>
    public static IReadOnlyList<ChangeRecord> Records(string root) =>
        GitChange.Touched(root).Where(path => path.StartsWith(C1ChangeRecord.Directory) && path.EndsWith(Yaml))
            .Select(path => Documents.Read(Path.Combine(root, path), text => ChangeText.Record(path, text))).ToList();

    /// <summary>Whether the path is a change record this branch may still write: one its target branch does not have.</summary>
    public static bool OwnRecord(string root, string path) =>
        path.StartsWith(C1ChangeRecord.Directory) && path.EndsWith(Yaml) && !GitChange.OnTarget(root, path);

    public static FinishState Finish(string root, HookEvent hook) =>
        hook.HeldUp ? Finishing.Read(Files.Read(FinishPath(root, hook))) : Finishing.Fresh;

    public static void Remember(string root, HookEvent hook, FinishState state) =>
        Files.Write(FinishPath(root, hook), Finishing.Text(state));

    /// <summary>The commit whose tests were last run ahead.</summary>
    public static string CheckedAhead(string root) => Files.Read(Path.Combine(root, Layout.Ahead));

    public static void RememberAhead(string root, string commit) => Files.Write(Path.Combine(root, Layout.Ahead), commit);

    /// <summary>The hints this agent has not been given yet; they count as given from now on.</summary>
    public static IReadOnlyList<Hint> Untold(string root, HookEvent hook, IReadOnlyList<Hint> hints)
    {
        var path = ToldPath(root, hook);
        var told = Files.Read(path).Split('\n');
        var fresh = hints.Where(hint => !told.Contains(hint.Name)).ToList();
        if (fresh.Count > 0)
        {
            Files.Append(path, string.Concat(fresh.Select(hint => hint.Name + "\n")));
        }

        return fresh;
    }

    /// <summary>After its context was compacted an agent no longer knows what it was told.</summary>
    public static void Forget(string root, HookEvent hook) => Files.Write(ToldPath(root, hook), "");

    private static string FinishPath(string root, HookEvent hook) => Path.Combine(root, Layout.Session(hook.Session), "finish");

    private static string ToldPath(string root, HookEvent hook) =>
        Path.Combine(root, Layout.Session(hook.Session), Layout.FileName($"told-{hook.Subagent}"));
}
