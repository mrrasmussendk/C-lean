using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Cli;

/// <summary>
/// `c-lean hook --ahead`: does the slow part of the check while the agent works on. When a session starts it makes the
/// results of the base ready. After a commit it runs the tests and the mutants on a copy of that commit, and wakes the
/// agent only for a blocking finding it has not been told. The results are stored, so the check at the end finds them.
/// </summary>
internal static class AheadHook
{
    private const string Heading = "c-lean checked your last commit in the background. These findings will block the change. Fix them, unless a later edit of yours already does:";

    public static int Run(HookEvent hook)
    {
        var root = hook.Directory;
        var config = InputReader.Config(root);
        var start = GitChange.Start(root);
        var head = GitChange.Commit(root, "HEAD");
        var starting = hook.Name == "SessionStart";
        if (!config.Hooks.Ahead || config.Tests.Commands.Count == 0 || start == "HEAD"
            || (!starting && (head == start || head == HookFiles.CheckedAhead(root))))
        {
            return C6Hardening.Passed;
        }

        Processes.GiveWay();
        using var claim = CheckClaim.RunAhead(root, head);
        if (claim is null)
        {
            return C6Hardening.Passed;
        }

        var copy = GitChange.Tree(root, "ahead", head);
        if (starting)
        {
            RevisionCheck.Prepare(new Examination(copy, root, start, InputReader.Config(copy)));
            return C6Hardening.Passed;
        }

        return Checked(hook, copy, head);
    }

    private static int Checked(HookEvent hook, string copy, string head)
    {
        var root = hook.Directory;
        var findings = CheckCommand.Ahead(copy, root).Where(C6Hardening.Stops).ToList();
        HookFiles.RememberAhead(root, head);
        var fresh = HookFiles.Untold(root, hook, findings.Select(finding => new Hint($"ahead:{finding.Fingerprint}", "")).ToList())
            .Select(hint => hint.Name).ToHashSet();
        var untold = findings.Where(finding => fresh.Contains($"ahead:{finding.Fingerprint}")).ToList();
        return untold.Count == 0 ? C6Hardening.Passed : HookCommand.Tell([Heading, .. Report.Lines(root, untold)]);
    }
}
