using System.Globalization;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>One coding agent: the command that runs it without a person, and how to read its answer. The prompt goes to its standard input.</summary>
internal sealed record Agent(string Name, Func<AgentTurn, IReadOnlyList<string>> Arguments, Func<string, AgentReply> Read)
{
    /// <summary>Whether it says what a turn cost, which a spending limit needs.</summary>
    public bool Priced { get; init; } = true;

    /// <summary>Whether the cost it reports is that of the whole session so far instead of the turn.</summary>
    public bool CountsSession { get; init; }
}

/// <summary>The agents `c-lean run` can drive. All a new one needs is an entry here and a reader in AgentText.</summary>
internal static class Agents
{
    private const int NotStarted = 127;
    private const int SecondsPerMinute = 60;
    private const int ErrorLimit = 1000;

    public static readonly IReadOnlyList<Agent> All =
    [
        new("claude", Claude, AgentText.Claude) { CountsSession = true },
        new("codex", Codex, AgentText.Codex) { Priced = false },
        new("opencode", OpenCode, AgentText.OpenCode),
    ];

    public static AgentReply Run(string root, Agent agent, AgentTurn turn)
    {
        var result = Processes.Run(new ProcessCall(agent.Name, agent.Arguments(turn), root) { Input = turn.Prompt, TimeoutSeconds = turn.Minutes * SecondsPerMinute });
        if (result.ExitCode == NotStarted)
        {
            throw new GateFailure($"`{agent.Name}` could not be started. Install it, log in to it once, and check that it is on PATH. {result.Error.Trim()}");
        }

        var reply = agent.Read(result.Output);
        var error = result.Error.Trim();
        return result.ExitCode == 0 || reply.Failure.Length > 0 ? reply
            : reply with { Failure = $"exit {result.ExitCode}. {(error.Length > ErrorLimit ? error[^ErrorLimit..] : error)}" };
    }

    private static IReadOnlyList<string> Claude(AgentTurn turn) =>
    [
        "-p", "--output-format", "json", "--permission-mode", turn.FullAccess ? "bypassPermissions" : "acceptEdits",
        .. Option("--resume", turn.Session), .. Option("--model", turn.Model),
        .. turn.Budget is { } left ? Option("--max-budget-usd", left.ToString("0.####", CultureInfo.InvariantCulture)) : [],
    ];

    /// <summary>A resumed session does not remember its sandbox and would fall back to reading only, and `resume` has no flag for it.</summary>
    private static IReadOnlyList<string> Codex(AgentTurn turn) =>
    [
        "exec", .. turn.Session.Length > 0 ? new[] { "resume" } : [], "--json",
        .. turn.FullAccess ? new[] { "--dangerously-bypass-approvals-and-sandbox" } : ["-c", "sandbox_mode=\"workspace-write\""],
        .. Option("--model", turn.Model), .. turn.Session.Length > 0 ? new[] { turn.Session } : [], "-",
    ];

    private static IReadOnlyList<string> OpenCode(AgentTurn turn) =>
        ["run", "--format", "json", .. turn.FullAccess ? new[] { "--auto" } : [], .. Option("--session", turn.Session), .. Option("--model", turn.Model)];

    private static IReadOnlyList<string> Option(string name, string value) => value.Length > 0 ? [name, value] : [];
}
