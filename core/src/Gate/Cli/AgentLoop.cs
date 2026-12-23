using System.Globalization;
using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Cli;

/// <summary>A piece of work for a coding agent: what it is told first, and how c-lean sees what is still open.</summary>
internal sealed record AgentWork(string Root, Agent Agent, AgentTurn Turn, int Rounds)
{
    public string Brief { get; init; } = "";

    public Func<IReadOnlyList<OpenItem>> Open { get; init; } = () => [];

    public Action<RunRound> Remember { get; init; } = _ => { };
}

/// <summary>Where the work stands. `Stopped` is why no further round makes sense, or empty.</summary>
internal sealed record WorkProgress(IReadOnlyList<OpenItem> Open)
{
    public string Session { get; init; } = "";

    public double Spent { get; init; }

    public string Stopped { get; init; } = "";

    public bool Conflict { get; init; }

    public bool Done => Open.Count == 0 && !Conflict;
}

/// <summary>
/// Sends an agent to work until nothing is open. The loop is outside the agent and uses nothing but its command line,
/// so it is the same for every agent, and what the agent says about its work does not count.
/// </summary>
internal static class AgentLoop
{
    private const string MinutesDefault = "60";

    public static readonly IReadOnlyList<CommandOption> Choices =
    [
        new("--agent", "name", $"The coding agent: {string.Join(", ", Agents.All.Select(agent => agent.Name))}. Required."),
        new("--task", "path", "A text file with the task in full."),
        new("--model", "name", "The model, in the agent's own notation (default: the agent's setting)."),
        new("--rounds", "number", "How often the agent may be sent to work (default: 4)."),
        new("--minutes", "number", $"How long one round may take (default: {MinutesDefault})."),
        new("--budget", "dollars", "Start no round after this much is spent. Not for codex, which does not report cost."),
        new("--full-access", "", "Let the agent run any command without asking. Only in a container or on a machine you can lose."),
    ];

    /// <summary>The agent and its limits as the command line gives them.</summary>
    public static AgentWork Read(IReadOnlyList<string> arguments)
    {
        var names = string.Join(", ", Agents.All.Select(agent => agent.Name));
        var agent = Agents.All.FirstOrDefault(agent => agent.Name == Options.Value(arguments, "--agent", ""))
            ?? throw new GateFailure($"--agent must be one of {names}. Example: --agent {Agents.All[0].Name}");
        var budget = Options.Has(arguments, "--budget") ? Number(arguments, "--budget", "") : (double?)null;
        if (budget is not null && !agent.Priced)
        {
            throw new GateFailure($"{agent.Name} does not report what it costs, so --budget cannot hold. Use --rounds and --minutes.");
        }

        var turn = new AgentTurn("", "")
        {
            Model = Options.Value(arguments, "--model", ""), Budget = budget,
            FullAccess = Options.Has(arguments, "--full-access"), Minutes = Whole(arguments, "--minutes", MinutesDefault),
        };
        return new AgentWork(Options.Value(arguments, Options.RootOption, Options.Here), agent, turn, Whole(arguments, "--rounds", "4"));
    }

    /// <summary>The text of --task, or empty without one.</summary>
    public static string Task(IReadOnlyList<string> arguments)
    {
        var path = Options.Value(arguments, "--task", "");
        return path.Length == 0 || Files.Exists(path) ? Files.Read(path) : throw new GateFailure($"--task {path}: there is no such file.");
    }

    public static WorkProgress Run(AgentWork work)
    {
        var progress = new WorkProgress(work.Open());
        for (var round = 1; round <= work.Rounds && progress.Open.Count > 0 && progress.Stopped.Length == 0; round++)
        {
            progress = Round(work, progress, round);
        }

        return progress.Done || progress.Stopped.Length > 0 ? progress : progress with { Stopped = $"not done after {work.Rounds} rounds" };
    }

    private static WorkProgress Round(AgentWork work, WorkProgress before, int number)
    {
        var brief = before.Session.Length > 0 ? "" : work.Brief + "\n";
        var turn = work.Turn with { Prompt = brief + RunRules.Report(before.Open), Session = before.Session, Budget = work.Turn.Budget - before.Spent };
        Surroundings.Print($"round {number}: {work.Agent.Name} works on {Names(before.Open)}");
        var conflicts = Conflicts(work.Root);
        var reply = Agents.Run(work.Root, work.Agent, turn);
        var spent = work.Agent.CountsSession && before.Session.Length > 0 ? Math.Max(before.Spent, reply.Cost ?? 0) : before.Spent + (reply.Cost ?? 0);
        var open = work.Open();
        double? cost = reply.Cost is null ? null : spent - before.Spent;
        work.Remember(new RunRound(work.Agent.Name, reply.Session, cost, open.Select(item => item.Name).ToList()));
        Surroundings.Print($"round {number}: {(open.Count == 0 ? "everything holds" : $"still open: {Names(open)}")}{(cost is { } dollars ? $" ({Dollars(dollars)})" : "")}");
        var filed = Conflicts(work.Root) > conflicts;
        return new WorkProgress(open)
        {
            Session = reply.Session, Spent = spent, Conflict = filed,
            Stopped = filed ? $"the agent filed a conflict; it waits for you in {Layout.Conflicts}/"
                : reply.Failure.Length > 0 ? $"{work.Agent.Name} stopped with an error: {reply.Failure}"
                : spent >= work.Turn.Budget ? $"the budget is spent ({Dollars(spent)})" : "",
        };
    }

    public static int ExitCode(WorkProgress progress) =>
        progress.Done ? C6Hardening.Passed : progress.Conflict ? C6Hardening.ConflictFiled : C6Hardening.Blocked;

    public static string Ending(WorkProgress progress) =>
        $"{(progress.Done ? "done" : progress.Stopped)}{(progress.Spent > 0 ? $", {Dollars(progress.Spent)} spent" : "")}";

    private static int Whole(IReadOnlyList<string> arguments, string name, string fallback)
    {
        var number = Number(arguments, name, fallback);
        return number >= 1 && number == Math.Floor(number) ? (int)number : throw new GateFailure($"{name} must be a whole number of at least 1.");
    }

    private static double Number(IReadOnlyList<string> arguments, string name, string fallback) =>
        double.TryParse(Options.Value(arguments, name, fallback), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number : throw new GateFailure($"{name} must be a number above 0.");

    private static int Conflicts(string root) => Files.Count(Path.Combine(root, Layout.Conflicts));

    private static string Names(IReadOnlyList<OpenItem> open) => string.Join(", ", open.Select(item => item.Name));

    private static string Dollars(double amount) => "$" + amount.ToString("0.00", CultureInfo.InvariantCulture);
}
