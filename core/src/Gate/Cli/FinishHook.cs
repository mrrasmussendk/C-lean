using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>
/// When the agent finishes: checks every file the change touched, which includes those written through a shell, and holds
/// the agent up while findings are left. It lets go after `hooks.finish_attempts` tries, or when the same findings keep
/// coming back: a finding the agent cannot fix must not keep it running for ever. The person who runs it is told so.
/// </summary>
internal static class FinishHook
{
    private const string Heading = "c-lean: files changed on this branch break rules of this repository. Fix them before you finish. If one rule and the task cannot both be satisfied in a file, run `c-lean conflict \"<why>\" --rule <ID> --file <path>`; every other finding still has to be fixed:";

    public static int Run(HookEvent hook)
    {
        var root = hook.Directory;
        var limit = InputReader.Config(root).Hooks.FinishAttempts;
        var files = GitChange.Touched(root);
        var examined = FinishCheck.Examine(root, files);
        if (!examined.Judged)
        {
            return C6Hardening.Passed;
        }

        var stopping = examined.Findings.Where(C6Hardening.Stops).Select(finding => finding.Fingerprint).ToList();
        var state = Finishing.Next(HookFiles.Finish(root, hook), stopping);
        var released = stopping.Count > 0 && Finishing.Releases(state, limit);
        HookFiles.Remember(root, hook, state);
        CheckLog.Write(root, new Measured(Stats.Finish, examined.Seconds, examined.ExitCode)
        {
            Context = Caller.Of(hook) with { Attempt = state.Attempt },
            Released = released,
        }, examined.Findings);
        return stopping.Count == 0 ? C6Hardening.Passed
            : released ? Release(stopping.Count, state)
            : HookCommand.Tell([Heading, .. FileCheck.Lines(root, examined, $"{files.Count} changed files"), $"c-lean: finish attempt {state.Attempt} of {limit}"]);
    }

    private static int Release(int findings, FinishState state)
    {
        Surroundings.Print(HookText.Notice($"c-lean: the agent finished with {findings} findings left after {state.Attempt} finish checks. The change cannot merge yet; run `c-lean check` to see them."));
        return C6Hardening.Passed;
    }
}
