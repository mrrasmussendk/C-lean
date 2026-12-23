using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Cli;

/// <summary>
/// `c-lean plan`: has a coding agent turn a task into a change record with checks, before any of the work is done. It
/// accepts only checks that can prove something; whether they ask for the right thing is for a person to read.
/// </summary>
internal static class PlanCommand
{
    private const string Scenarios = "--scenarios";

    public static readonly IReadOnlyList<CommandOption> Choices =
        [.. AgentLoop.Choices, new(Scenarios, "", "Require given, when, then and a check for every criterion, also where the task can be read in two ways.")];

    public static int Run(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var work = AgentLoop.Read(arguments);
        var (root, id, task) = (work.Root, ChangeCommands.Id(words), AgentLoop.Task(arguments));
        InputReader.Config(root);
        if (task.Trim().Length == 0)
        {
            throw new GateFailure($"--task <path> is required: the text the checks are written from. Example: c-lean plan {id} --task task.md --agent {work.Agent.Name}");
        }

        if (RunFiles.Tracked(root).Contains(Layout.Record(id)))
        {
            throw new GateFailure($"{Layout.Record(id)} is committed already. Edit it yourself, or choose another id.");
        }

        var before = RunFiles.Loose(root);
        var style = Options.Has(arguments, Scenarios) ? PlanStyle.Scenarios : PlanStyle.Sentences;
        var progress = AgentLoop.Run(work with { Brief = PlanRules.Brief(id, task, style), Open = () => Open(root, id, before, style) });
        Surroundings.Print("");
        Surroundings.Print($"c-lean plan: {AgentLoop.Ending(progress)}");
        foreach (var line in progress.Done ? Proposal(root, id) : progress.Open.Select(item => $"  open  {item.Name}: {item.Detail}"))
        {
            Surroundings.Print(line);
        }

        return AgentLoop.ExitCode(progress);
    }

    private static IReadOnlyList<string> Proposal(string root, string id) =>
    [
        .. ChangeStatus.Summary(ChangeStatus.Existing(root, id)),
        $"Read the checks in {PlanRules.Checks(id)}: they decide what counts as done. Commit them with the record, then run `c-lean run {id}`.",
    ];

    private static IReadOnlyList<OpenItem> Open(string root, string id, IReadOnlyDictionary<string, string> before, PlanStyle style)
    {
        var strayed = RunFiles.Loose(root).Where(file => before.GetValueOrDefault(file.Key, "") != file.Value).Select(file => file.Key)
            .Concat(before.Keys.Except(RunFiles.Loose(root).Keys)).Where(path => !PlanRules.Allowed(id, path)).ToList();
        if (strayed.Count > 0)
        {
            return [new OpenItem("other files", $"Only {Layout.Record(id)} and {PlanRules.Checks(id)} may be written now. The work itself comes later. Undo your changes to: {string.Join(", ", strayed)}.")];
        }

        try
        {
            return Files.Exists(Path.Combine(root, Layout.Record(id))) ? Judge(root, id, style)
                : [new OpenItem("change record", $"{Layout.Record(id)} is not there yet.")];
        }
        catch (GateFailure unreadable)
        {
            return [new OpenItem("change record", unreadable.Message)];
        }
    }

    private static IReadOnlyList<OpenItem> Judge(string root, string id, PlanStyle style)
    {
        var record = ChangeStatus.Existing(root, id);
        var problems = PlanRules.Problems(id, record, style);
        if (problems.Count > 0)
        {
            return [new OpenItem("change record", string.Join('\n', problems))];
        }

        var checks = record.Acceptance.Where(check => check.IsTest).ToList();
        var results = checks.ToDictionary(check => check.Id, check => AcceptanceFiles.Execute(root, check).ExitCode);
        var unproven = RunRules.Unproven(checks, results);
        return unproven.Count == 0 ? [] : [new OpenItem("checks", string.Join('\n', unproven))];
    }
}
