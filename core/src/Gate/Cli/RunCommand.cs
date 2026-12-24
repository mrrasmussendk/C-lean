using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Cli;

/// <summary>`c-lean run`: has a coding agent do a change, and decides itself whether it is done.</summary>
internal static class RunCommand
{
    private const int OutputLimit = 4000;
    private const string ChangedFiles = "changed files";
    private const string AgentDecides = "--agent-decides";

    public static readonly IReadOnlyList<CommandOption> Choices =
        [
        .. AgentLoop.Choices,
        new("--fresh", "", "Forget an earlier run of this change and record the state before the work again."),
        new(AgentDecides, "", $"Start although the record still has points that start with `{OpenQuestions.Mark}`; the agent chooses."),
    ];

    public static int Run(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var work = AgentLoop.Read(arguments);
        var record = Ready(work.Root, ChangeCommands.Id(words));
        if (!Options.Has(arguments, AgentDecides))
        {
            RequireAnswers(record);
        }

        var task = AgentLoop.Task(arguments);
        var earlier = Earlier(work.Root, record);
        var state = Opening(work.Root, record, Options.Has(arguments, "--fresh") ? null : RunFiles.Earlier(work.Root, record)) ?? RunFiles.Begin(work.Root, record, earlier);
        var unproven = RunRules.Unproven(Checks(record), state.Before);
        if (unproven.Count > 0)
        {
            Tell(["The run did not start, and no agent was called. These checks prove nothing yet:", .. unproven.Select(line => $"  {line}")]);
            return C6Hardening.Blocked;
        }

        var held = RunFiles.CheckFiles(work.Root, record);
        var holding = EarlierChecks.Holding(earlier.Checks, state.Before);
        RunFiles.Save(work.Root, record, state);
        Tell([$"c-lean run: {record.Id} with {work.Agent.Name}, at most {work.Rounds} rounds",
            $"The agent may not change: {string.Join(", ", held)} and {state.Fixed.Count} files in all",
            .. Inherited(earlier.Checks, holding)]);
        var progress = AgentLoop.Run(work with
        {
            Brief = RunRules.Brief(record, task, held, holding),
            Open = () => Open(work.Root, [.. Checks(record), .. holding], state),
            Remember = round => RunFiles.Save(work.Root, record, state = state with { Rounds = [.. state.Rounds, round] }),
        });
        RunFiles.Save(work.Root, record, state with { Outcome = progress.Done ? "done" : progress.Stopped });
        Tell(Closing(record, holding, progress));
        return AgentLoop.ExitCode(progress);
    }

    private static IReadOnlyList<AcceptanceCriterion> Checks(ChangeRecord record) =>
        record.Acceptance.Where(check => check.IsTest).ToList();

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

        if (Checks(record).Count == 0)
        {
            throw new GateFailure($"{record.Path} has no acceptance criterion that a command can check, so nothing could tell when the work is done. `c-lean plan` has an agent write them, or add one: {{id: total, description: What must hold, verification: {{type: test, command: tools/verify-total}}}}.");
        }

        var loose = RunFiles.Uncommitted(root, RunFiles.CheckFiles(root, record));
        return loose.Count == 0 ? record : throw new GateFailure($"commit these first, so that what the agent must leave alone can be restored: {string.Join(", ", loose)}.");
    }

    /// <summary>What the task leaves open is for the person who asked for the work.</summary>
    private static void RequireAnswers(ChangeRecord record)
    {
        var questions = OpenQuestions.In(record);
        if (questions.Count > 0)
        {
            throw new GateFailure($"{record.Path} still has {questions.Count} open questions:\n{string.Join('\n', questions.Select(question => $"  {question}"))}\nReplace each with what must hold, and commit the record. Or pass {AgentDecides} to let the agent choose.");
        }
    }

    private static EarlierWork Earlier(string root, ChangeRecord record)
    {
        var earlier = RunFiles.EarlierWork(root, record);
        var unknown = EarlierChecks.Unknown(record, earlier.Records);
        if (unknown.Count > 0)
        {
            throw new GateFailure($"{record.Path}: {string.Join(" ", unknown)}");
        }

        var loose = RunFiles.Uncommitted(root, earlier.Files);
        return loose.Count == 0 ? earlier : throw new GateFailure($"commit or restore these first, because the checks of earlier changes consist of them: {string.Join(", ", loose)}.");
    }

    private static IReadOnlyList<string> Inherited(IReadOnlyList<AcceptanceCriterion> standing, IReadOnlyList<AcceptanceCriterion> holding) =>
    [
        .. holding.Count > 0 ? new[] { $"Checks of earlier changes that must keep passing: {holding.Count}" } : [],
        .. standing.Except(holding).Select(check => $"  does not count, it already fails: {check.Id}"),
    ];

    /// <summary>The earlier run to go on from, or null when there is none and the state before the work is still to be recorded.</summary>
    private static RunState? Opening(string root, ChangeRecord record, RunState? earlier)
    {
        if (earlier is null)
        {
            return null;
        }

        var changed = RunFiles.Changed(root, earlier);
        return changed.Count == 0 ? earlier : throw new GateFailure($"{string.Join(", ", changed)}: not as it was when this run began. Restore it, or start over with --fresh if you changed it yourself.");
    }

    /// <summary>
    /// What is not right yet. Checks count for nothing while the files they consist of are changed, and the code rules
    /// wait until the checks pass: first right, then clean. The agent is not asked to repair files it may not touch.
    /// </summary>
    private static IReadOnlyList<OpenItem> Open(string root, IReadOnlyList<AcceptanceCriterion> checks, RunState state)
    {
        var changed = RunFiles.Changed(root, state);
        if (changed.Count > 0)
        {
            return [new OpenItem(ChangedFiles, $"These files must stay as they were, and the checks do not count until they do. Restore them exactly: {string.Join(", ", changed)}.")];
        }

        var failed = checks.Select(check => (check, result: AcceptanceFiles.Execute(root, check)))
            .Where(ran => ran.result.ExitCode != 0).Select(ran => new OpenItem(ran.check.Id, Failure(ran.check, ran.result))).ToList();
        if (failed.Count > 0)
        {
            return failed;
        }

        var examined = FinishCheck.Examine(root, GitChange.Touched(root).Where(path => !state.Fixed.ContainsKey(path)).ToList());
        return examined.ExitCode == C6Hardening.Passed ? [] : [new OpenItem("code rules", string.Join('\n', FileCheck.Lines(root, examined, "the changed files")))];
    }

    private static string Failure(AcceptanceCriterion check, ProcessResult result)
    {
        var output = $"{result.Output}\n{result.Error}".Trim();
        return $"{check.Description}\n`{check.Command}` failed (exit {result.ExitCode}):\n\n{(output.Length > OutputLimit ? "…" + output[^OutputLimit..] : output)}";
    }

    private static IReadOnlyList<string> Closing(ChangeRecord record, IReadOnlyList<AcceptanceCriterion> holding, WorkProgress progress) =>
    [
        "", $"c-lean run: {AgentLoop.Ending(progress)}",
        .. Checks(record).Select(check => $"  {Verdict(check, progress)}  {C1ChangeRecord.Describe(check)}"),
        .. holding.GroupBy(check => Verdict(check, progress)).Select(group => $"  {group.Key}  {group.Count()} of earlier changes"),
        .. progress.Open.Where(item => record.Acceptance.All(check => check.Id != item.Name)).Select(item => $"  open        {item.Name}: {item.Detail}"),
        .. record.Acceptance.Where(criterion => !criterion.IsTest).Select(criterion => $"  you decide  {C1ChangeRecord.Describe(criterion)}"),
        $"  evidence    {Layout.Run(record.Id)}",
        progress.Done ? "Nothing is committed. Review the changes, commit them, then run `c-lean check`."
            : "The work so far is in the working tree. The same command goes on from there, also with another agent.",
    ];

    private static string Verdict(AcceptanceCriterion check, WorkProgress progress) =>
        progress.Open.Any(item => item.Name == check.Id) ? "fails     "
        : progress.Open.Any(item => item.Name == ChangedFiles) ? "not run   "
        : check.PassesBefore ? "still pass" : "now passes";

    private static void Tell(IReadOnlyList<string> lines)
    {
        foreach (var line in lines)
        {
            Surroundings.Print(line);
        }
    }
}
