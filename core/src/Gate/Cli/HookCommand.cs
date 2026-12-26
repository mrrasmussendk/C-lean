using System.Text.Json;
using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>
/// `c-lean hook`: the agent hook. It reads the hook event on standard input. Exit code 2 with a reason on standard error
/// is how a hook refuses a tool call, returns findings on an edit, or keeps the agent from finishing.
/// If the gate itself fails here the agent is not held up; CI is the gate.
/// </summary>
internal static class HookCommand
{
    public const int Feedback = 2;
    public const int NotBlocking = 1;

    private const string AfterEdit = "c-lean: the file you just edited breaks rules of this repository. Fix the code now, before editing anything else:";

    public const string Ahead = "--ahead";

    public static int Run(IReadOnlyList<string> arguments)
    {
        try
        {
            var hook = Read(Surroundings.ReadInput());
            return Options.Has(arguments, Ahead) ? AheadHook.Run(hook) : hook.Name switch
            {
                "PreToolUse" => BeforeToolHook.Run(hook),
                "SessionStart" => BeforeToolHook.Restart(hook),
                "Stop" => FinishHook.Run(hook),
                _ => Edited(hook),
            };
        }
        catch (Exception failure) when (failure is GateFailure or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            Surroundings.PrintError($"c-lean hook: could not check the change: {failure.Message}");
            return NotBlocking;
        }
    }

    private static int Edited(HookEvent hook)
    {
        if (hook.File.Length == 0)
        {
            return C6Hardening.Passed;
        }

        var examined = FileCheck.AfterEdit(hook.Directory, hook.File, Caller.Of(hook));
        return examined.ExitCode == C6Hardening.Passed ? C6Hardening.Passed
            : Tell([AfterEdit, .. FileCheck.Lines(hook.Directory, examined, Files.Relative(hook.Directory, hook.File))]);
    }

    /// <summary>Hands the lines to the agent.</summary>
    public static int Tell(IReadOnlyList<string> lines)
    {
        foreach (var line in lines)
        {
            Surroundings.PrintError(line);
        }

        return Feedback;
    }

    /// <summary>The event, with the repository's root as its directory. The agent may have moved below the root, so the root is looked for upwards.</summary>
    private static HookEvent Read(string input)
    {
        try
        {
            var hook = HookText.Event(input);
            var directory = hook.Directory.Length > 0 ? hook.Directory : Options.Here;
            var above = Guide.RootAbove(directory);
            return hook with
            {
                Directory = above.Length > 0 ? above : directory,
                File = hook.File.Length > 0 ? Files.Absolute(Path.Combine(directory, hook.File)) : "",
            };
        }
        catch (JsonException problem)
        {
            throw new GateFailure($"standard input is not a hook event: {problem.Message} `c-lean hook` is run by the agent's hook, which passes the event as JSON.");
        }
    }
}
