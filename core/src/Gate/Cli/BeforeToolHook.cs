using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>
/// Before the agent reads or edits a file: refuses an edit of a protected path, and with `hooks.guidance: scoped` tells
/// the agent about the component the file belongs to. Files written through a shell are not seen here; HD02 in CI sees them.
/// </summary>
internal static class BeforeToolHook
{
    private const string Reading = "Read";
    private const string Outside = "../";

    public static int Run(HookEvent hook)
    {
        var root = hook.Directory;
        var path = hook.File.Length == 0 ? "" : Files.Relative(root, hook.File);
        if (path.Length == 0 || path.StartsWith(Outside) || Path.IsPathRooted(path))
        {
            return C6Hardening.Passed;
        }

        var config = InputReader.Config(root);
        if (hook.Tool != Reading && Glob.MatchesAny(config.Protected, path) && !HookFiles.OwnRecord(root, path))
        {
            return HookCommand.Tell([$"c-lean: {path} is protected: `protected` in gate.yaml reserves it for humans, so this edit was refused. Do not write it another way, such as through the shell; HD02 blocks that in CI. If the task cannot be done without it, tell the person who asked what has to change in it."]);
        }

        return config.Hooks.IsScoped
            ? Hint(hook, Guidance.For(InputReader.Architecture(root), HookFiles.Records(root), path))
            : C6Hardening.Passed;
    }

    /// <summary>After a compaction the agent has lost what it was told, so the change record is told again now and each component when it is next opened.</summary>
    public static int Restart(HookEvent hook)
    {
        if (!InputReader.Config(hook.Directory).Hooks.IsScoped)
        {
            return C6Hardening.Passed;
        }

        HookFiles.Forget(hook.Directory, hook);
        return Hint(hook, HookFiles.Records(hook.Directory).Select(Guidance.Change).ToList());
    }

    private static int Hint(HookEvent hook, IReadOnlyList<Hint> hints)
    {
        var fresh = HookFiles.Untold(hook.Directory, hook, hints);
        if (fresh.Count > 0)
        {
            Surroundings.Print(HookText.Context(hook.Name, string.Join("\n\n", fresh.Select(hint => hint.Text))));
        }

        return C6Hardening.Passed;
    }
}
