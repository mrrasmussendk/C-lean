using System.Text.Json;
using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>
/// `c-lean hook`: the agent hook. It reads the hook event on standard input and hands findings back to the agent: on
/// standard error with exit code 2, which is how an agent hook says "fix this". After an edit it checks that file. When
/// the agent finishes it checks every file the change touched, which includes those written through a shell.
/// A hook gives fast feedback only. If the gate itself fails here the agent is not held up; CI is the gate.
/// </summary>
internal static class HookCommand
{
    public const int Feedback = 2;
    public const int NotBlocking = 1;

    private const string Finished = "Stop";
    private const string AfterEdit = "c-lean: the file you just edited breaks rules of this repository. Fix the code now, before editing anything else:";
    private const string AtFinish = "c-lean: files changed on this branch break rules of this repository. Fix them before you finish. If a rule and the task cannot both be satisfied, run `c-lean conflict \"<rule and why>\"`:";

    public static int Run()
    {
        try
        {
            var hook = Read(Surroundings.ReadInput());
            return hook.Name == Finished ? Finish(hook) : Edit(hook);
        }
        catch (GateFailure failure)
        {
            Surroundings.PrintError($"c-lean hook: could not check the change: {failure.Message}");
            return NotBlocking;
        }
    }

    private static int Edit(HookEvent hook) =>
        hook.File.Length == 0 ? C6Hardening.Passed : Show(FileCheck.Check(hook.Root, hook.File), AfterEdit);

    /// <summary>
    /// Holds the agent up once. The second time it stops, or when it has filed a conflict, it may: a finding it
    /// cannot fix must not keep it running for ever.
    /// </summary>
    private static int Finish(HookEvent hook)
    {
        if (hook.HeldUp)
        {
            return C6Hardening.Passed;
        }

        var files = GitChange.Touched(hook.Root);
        return files.Any(file => file.StartsWith(C6Hardening.ConflictDirectory))
            ? C6Hardening.Passed
            : Show(FileCheck.CheckAll(hook.Root, files), AtFinish);
    }

    private static int Show(FileResult result, string heading)
    {
        if (result.ExitCode == C6Hardening.Passed)
        {
            return C6Hardening.Passed;
        }

        foreach (var line in result.Lines.Prepend(heading))
        {
            Surroundings.PrintError(line);
        }

        return Feedback;
    }

    /// <summary>The fields of a hook event the gate uses. The agent may have moved below the root, so the root is looked for upwards.</summary>
    private static HookEvent Read(string input)
    {
        try
        {
            using var document = JsonDocument.Parse(input);
            var root = document.RootElement;
            var directory = Json.Text(root, "cwd") is { Length: > 0 } given ? given : Options.Here;
            var above = Guide.RootAbove(directory);
            var file = Json.Text(Json.Object(root, "tool_input"), "file_path");
            return new HookEvent(Json.Text(root, "hook_event_name"), above.Length > 0 ? above : directory,
                file.Length > 0 ? Files.Absolute(Path.Combine(directory, file)) : "", Json.Flag(root, "stop_hook_active"));
        }
        catch (JsonException problem)
        {
            throw new GateFailure($"standard input is not a hook event: {problem.Message} `c-lean hook` is run by the agent's hook, which passes the event as JSON.");
        }
    }

    private sealed record HookEvent(string Name, string Root, string File, bool HeldUp);
}
