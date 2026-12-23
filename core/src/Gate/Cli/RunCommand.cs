using System.Globalization;
using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Cli;

internal sealed record RunPlan(string Root, ChangeRecord Record, Agent Agent, AgentTurn Turn)
{
    public required string Task { get; init; }

    public required int Rounds { get; init; }
}

/// <summary>Where a run stands. `Stopped` is why no further round makes sense, or empty.</summary>
internal sealed record RunProgress(RunState State, IReadOnlyList<OpenItem> Open)
{
    public string Session { get; init; } = "";

    public double Spent { get; init; }

    public string Stopped { get; init; } = "";
}

/// <summary>
/// `c-lean run`: has a coding agent do a change, and decides itself whether it is done. The loop is outside the agent
/// and uses nothing but its command line, so it is the same for every agent.
/// </summary>
internal static class RunCommand
{
    private const string RoundsDefault = "4";
    private const string MinutesDefault = "60";
    private const int OutputLimit = 4000;

    public static readonly IReadOnlyList<CommandOption> Choices =
    [
        new("--agent", "name", $"The coding agent: {string.Join(", ", Agents.All.Select(agent => agent.Name))}. Required."),
        new("--task", "path", "A text file with the task in full, for what the acceptance criteria do not say."),
        new("--model", "name", "The model, in the agent's own notation (default: the agent's setting)."),
        new("--rounds", "number", $"How often the agent may be sent to work (default: {RoundsDefault})."),
        new("--minutes", "number", $"How long one round may take (default: {MinutesDefault})."),
        new("--budget", "dollars", "Start no round after this much is spent. Not for codex, which does not report cost."),
        new("--full-access", "", "Let the agent run any command without asking. Only in a container or on a machine you can lose."),
        new("--fresh", "", "Forget an earlier run of this change and record the state before the work again."),
    ];

    public static int Run(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var plan = Plan(arguments, ChangeCommands.Id(words));
        var state = Opening(plan, Options.Has(arguments, "--fresh") ? null : RunFiles.Earlier(plan.Root, plan.Record));
        var unproven = RunRules.Unproven(plan.Record.Acceptance.Where(check => check.IsTest).ToList(), state.Before);
        if (unproven.Count > 0)
        {
            Tell(["The run did not start, and no agent was called. These checks prove nothing yet:", .. unproven.Select(line => $"  {line}")]);
            return C6Hardening.Blocked;
        }

        RunFiles.Save(plan.Root, plan.Record, state);
        Tell([$"c-lean run: {plan.Record.Id} with {plan.Agent.Name}, at most {plan.Rounds} rounds",
            $"The agent may not change: {string.Join(", ", RunFiles.CheckFiles(plan.Root, plan.Record))} and {state.Fixed.Count} files in all"]);
        var progress = new RunProgress(state, Open(plan, state));
        for (var round = 1; round <= plan.Rounds && progress.Open.Count > 0 && progress.Stopped.Length == 0; round++)
        {
            progress = Round(plan, progress, round);
        }

        return Close(plan, progress);
    }

    private static RunPlan Plan(IReadOnlyList<string> arguments, string id)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var name = Options.Value(arguments, "--agent", "");
        var agent = Agents.All.FirstOrDefault(agent => agent.Name == name)
            ?? throw new GateFailure($"--agent must be one of {string.Join(", ", Agents.All.Select(agent => agent.Name))}. Example: c-lean run {id} --agent claude");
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
        return new RunPlan(root, Ready(root, id), agent, turn) { Task = Task(arguments), Rounds = Whole(arguments, "--rounds", RoundsDefault) };
    }

    private static string Task(IReadOnlyList<string> arguments)
    {
        var path = Options.Value(arguments, "--task", "");
        return path.Length == 0 || Files.Exists(path) ? Files.Read(path) : throw new GateFailure($"--task {path}: there is no such file.");
    }

    private static int Whole(IReadOnlyList<string> arguments, string name, string fallback)
    {
        var number = Number(arguments, name, fallback);
        return number >= 1 && number == Math.Floor(number) ? (int)number : throw new GateFailure($"{name} must be a whole number of at least 1.");
    }

    private static double Number(IReadOnlyList<string> arguments, string name, string fallback) =>
        double.TryParse(Options.Value(arguments, name, fallback), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number : throw new GateFailure($"{name} must be a number above 0.");

    /// <summary>The record, once a person could hand it to an agent: complete, approved where that is required, and with something to check.</summary>
    private static ChangeRecord Ready(string root, string id)
    {
        var config = InputReader.Config(root);
        var record = ChangeStatus.Existing(root, id);
        var problems = C1ChangeRecord.Unready(config with { RequireHumanApproval = config.RequireHumanApproval || config.Approvals is not null }, record);
        if (problems.Count > 0)
        {
            throw new GateFailure($"{record.Path} is not ready: {string.Join(" ", problems)}");
        }

        if (!record.Acceptance.Any(check => check.IsTest))
        {
            throw new GateFailure($"{record.Path} has no acceptance criterion that a command can check, so nothing could tell when the work is done. Add one: {{id: total, description: What must hold, verification: {{type: test, command: tools/verify-total}}}}.");
        }

        var loose = RunFiles.Uncommitted(root, RunFiles.CheckFiles(root, record));
        return loose.Count == 0 ? record : throw new GateFailure($"commit these first, so that what the agent must leave alone can be restored: {string.Join(", ", loose)}.");
    }

    /// <summary>Go on from an earlier run, or record how things are before the work.</summary>
    private static RunState Opening(RunPlan plan, RunState? earlier)
    {
        if (earlier is null)
        {
            return RunFiles.Begin(plan.Root, plan.Record);
        }

        var changed = RunFiles.Changed(plan.Root, earlier);
        return changed.Count == 0 ? earlier : throw new GateFailure($"{string.Join(", ", changed)}: not as it was when this run began. Restore it, or start over with --fresh if you changed it yourself.");
    }

    private static RunProgress Round(RunPlan plan, RunProgress before, int number)
    {
        var brief = before.Session.Length > 0 ? "" : RunRules.Brief(plan.Record, plan.Task, RunFiles.CheckFiles(plan.Root, plan.Record)) + "\n";
        var turn = plan.Turn with { Prompt = brief + RunRules.Report(before.Open), Session = before.Session, Budget = plan.Turn.Budget - before.Spent };
        Tell([$"round {number}: {plan.Agent.Name} works on {Names(before.Open)}"]);
        var conflicts = Conflicts(plan.Root);
        var reply = Agents.Run(plan.Root, plan.Agent, turn);
        var spent = plan.Agent.CountsSession && before.Session.Length > 0 ? Math.Max(before.Spent, reply.Cost ?? 0) : before.Spent + (reply.Cost ?? 0);
        var open = Open(plan, before.State);
        var round = new RunRound(plan.Agent.Name, reply.Session, reply.Cost is null ? null : spent - before.Spent, open.Select(item => item.Name).ToList());
        var state = before.State with { Rounds = [.. before.State.Rounds, round] };
        RunFiles.Save(plan.Root, plan.Record, state);
        Tell([$"round {number}: {(open.Count == 0 ? "everything holds" : $"still open: {Names(open)}")}{(round.Cost is { } cost ? $" ({Dollars(cost)})" : "")}"]);
        return new RunProgress(state, open)
        {
            Session = reply.Session, Spent = spent,
            Stopped = Conflicts(plan.Root) > conflicts ? RunEnd.Conflict
                : reply.Failure.Length > 0 ? $"{plan.Agent.Name} stopped with an error: {reply.Failure}"
                : spent >= plan.Turn.Budget ? $"the budget is spent ({Dollars(spent)})" : "",
        };
    }

    /// <summary>
    /// What is not right yet. Checks count for nothing while the files they consist of are changed, and the code rules
    /// wait until the checks pass: first right, then clean.
    /// </summary>
    private static IReadOnlyList<OpenItem> Open(RunPlan plan, RunState state)
    {
        var changed = RunFiles.Changed(plan.Root, state);
        if (changed.Count > 0)
        {
            return [new OpenItem("changed files", $"These files must stay as they were, and the checks do not count until they do. Restore them exactly: {string.Join(", ", changed)}.")];
        }

        var failed = plan.Record.Acceptance.Where(check => check.IsTest).Select(check => (check, result: AcceptanceFiles.Execute(plan.Root, check)))
            .Where(ran => ran.result.ExitCode != 0).Select(ran => new OpenItem(ran.check.Id, Failure(ran.check, ran.result))).ToList();
        if (failed.Count > 0)
        {
            return failed;
        }

        var examined = FileCheck.Examine(plan.Root, GitChange.Touched(plan.Root));
        return examined.ExitCode == C6Hardening.Passed ? [] : [new OpenItem("code rules", string.Join('\n', FileCheck.Lines(plan.Root, examined, "changed files")))];
    }

    private static string Failure(AcceptanceCriterion check, ProcessResult result)
    {
        var output = $"{result.Output}\n{result.Error}".Trim();
        return $"{check.Description}\n`{check.Command}` failed (exit {result.ExitCode}):\n\n{(output.Length > OutputLimit ? "…" + output[^OutputLimit..] : output)}";
    }

    private static int Close(RunPlan plan, RunProgress progress)
    {
        var done = progress.Open.Count == 0 && progress.Stopped != RunEnd.Conflict;
        var reason = done ? "done" : progress.Stopped.Length > 0 ? progress.Stopped : $"not done after {plan.Rounds} rounds";
        RunFiles.Save(plan.Root, plan.Record, progress.State with { Outcome = reason });
        var human = plan.Record.Acceptance.Where(criterion => !criterion.IsTest).Select(criterion => $"  you decide  {C1ChangeRecord.Describe(criterion)}");
        Tell(["", $"c-lean run: {reason}{(progress.Spent > 0 ? $", {Dollars(progress.Spent)} spent" : "")}",
            .. plan.Record.Acceptance.Where(check => check.IsTest).Select(check => $"  {Verdict(check, progress)}  {C1ChangeRecord.Describe(check)}"),
            .. progress.Open.Where(item => plan.Record.Acceptance.All(check => check.Id != item.Name)).Select(item => $"  open        {item.Name}: {item.Detail}"),
            .. human, $"  evidence    {Layout.Run(plan.Record.Id)}",
            done ? "Nothing is committed. Review the changes, commit them, then run `c-lean check`."
                : "The work so far is in the working tree. The same command goes on from there, also with another agent."]);
        return done ? C6Hardening.Passed : progress.Stopped == RunEnd.Conflict ? C6Hardening.ConflictFiled : C6Hardening.Blocked;
    }

    private static string Verdict(AcceptanceCriterion check, RunProgress progress) =>
        progress.Open.Any(item => item.Name == check.Id) ? "fails     "
        : progress.Open.Any(item => item.Name == "changed files") ? "not run   "
        : check.PassesBefore ? "still pass" : "now passes";

    private static int Conflicts(string root) => Files.Count(Path.Combine(root, Layout.Conflicts));

    private static string Names(IReadOnlyList<OpenItem> open) => string.Join(", ", open.Select(item => item.Name));

    private static string Dollars(double amount) => "$" + amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static void Tell(IReadOnlyList<string> lines)
    {
        foreach (var line in lines)
        {
            Surroundings.Print(line);
        }
    }
}

internal static class RunEnd
{
    public const string Conflict = "the agent filed a conflict; it waits for you in " + Layout.Conflicts + "/";
}
