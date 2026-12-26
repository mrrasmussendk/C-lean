namespace Gate.Cli;

internal sealed record CommandOption(string Name, string Value, string Description);

internal sealed record CommandEntry(string Name, string Description, Func<IReadOnlyList<string>, IReadOnlyList<string>, int> Run)
{
    public string Operand { get; init; } = "";
    public int MaximumWords { get; init; } = 1;
    public IReadOnlyList<CommandOption> Options { get; init; } = [];
    public string Usage => $"c-lean {Name}{(Operand.Length > 0 ? $" <{Operand}>" : "")} [options]";
}

/// <summary>One registration supplies dispatch, usage, option validation and help. Handlers own the behaviour.</summary>
internal static class CommandCatalogue
{
    public static readonly IReadOnlyList<CommandOption> Global =
    [
        new("--root", "dir", "Repository directory (default: current directory)."),
        new("--help", "", "Show help without executing the command; -h is an alias."),
        new("--version", "", "Print the core and specification versions."),
    ];

    private static readonly CommandOption Base = new("--base", "ref", "Compare with this Git ref (default: origin/main).");
    private static readonly CommandOption Offline = new("--offline", "", "Use saved interchange files; fitness ratchets have no base checkout.");

    public static readonly IReadOnlyList<CommandEntry> Entries =
    [
        new("init", "Set up configuration, architecture, CI and agent hooks.", (args, _) => InitCommand.Run(args)),
        new("doctor", "Check installed packages and specification versions.", (args, _) => DoctorCommand.Run(args)),
        new("update", "Install the latest stable standalone release.", (args, _) => UpdateCommand.Run(args))
        {
            Options = [new("--check", "", "Check for a newer release without installing it.")],
        },
        new("check", "Check a change, one stage, or one edited file.", (args, _) => CheckCommand.Run(args))
        {
            Options = [Base, Offline,
                new("--stage", "name", $"Stage: {string.Join(", ", Stages.Named.Select(stage => stage.Name))}, or all (default)."),
                new("--file", "path", "Fast native-rule feedback for one file; excludes contracts and repository extensions."),
                new(CheckCommand.KeepGoing, "", "Run the mutants even when the sources or the history already block the change."),
                new(CheckCommand.Fresh, "", "Run the tests even when the same code was tested before."),
                new(Report.JsonOption, "", "Print one JSON object instead of text; see spec/schemas/check-result.schema.json.")],
        },
        new("change new", "Create a change record to commit before implementation. Human approval is optional by default.", ChangeCommands.New) { Operand = "id" },
        new("change list", "List change records, waiting proposals first.", (args, _) => ChangeStatus.List(args)),
        new("change show", "Read a change record and its approval state.", ChangeStatus.Show) { Operand = "id" },
        new("change approve", "Approve as a non-implementer and commit the approval. Required with require_human_approval: true or verified GitHub reviews.", ChangeCommands.Approve) { Operand = "id" },
        new("plan", "Have a coding agent write a change record with checks from a task, before the work.", PlanCommand.Run) { Operand = "id", Options = PlanCommand.Choices },
        new("run", "Have a coding agent do a change, and check the result until it holds.", RunCommand.Run) { Operand = "id", Options = RunCommand.Choices },
        new("rules", "List built-in rules and repository extensions.", (args, _) => RuleCatalogue.Run(args)),
        new("explain", "Explain a rule or fitness function and its fix guidance.", ExplainCommand.Run) { Operand = "ID" },
        new("rule new", "Create a repository rule, initially off.", RuleScaffold.New) { Operand = "ID" },
        new("fitness", "Measure enabled fitness functions against fixed limits.", (args, _) => FitnessCommands.Run(args)),
        new("fitness new", "Create a fitness function, initially off.", FitnessCommands.New) { Operand = "ID" },
        new("policy check", "Check policy declarations without running repository commands.", (args, _) => PolicyCommand.Run(args)),
        new("contracts test", "Run the shared API examples against every implementation.", (args, _) => ContractCommand.Run(args)),
        new("tests nightly", "Build the full test kill matrix.", (args, _) => PruneCommand.Nightly(args)),
        new("tests prune", "List tests to review using the nightly matrix; never deletes tests.", (args, _) => PruneCommand.Run(args)),
        new("tests waive", "Accept one surviving mutant that no test can detect, as a non-implementer; commit the file it writes.", WaiveCommand.Run)
        {
            Operand = "mutant", Options = [new(WaiveCommand.Because, "text", "Why no test can fail for this mutant.")],
        },
        new("judge mint", "Mint advisory verdicts in CI.", (args, _) => MintCommand.Run(args)) { Options = [Base, Offline] },
        new("conflict", "File a conflict for human review and exit 3.", ChangeCommands.Conflict)
        {
            Operand = "text", MaximumWords = int.MaxValue,
            Options = [new("--rule", "ID", "The rule that cannot be satisfied; needs --file."), new("--file", "path", "The file it is about; needs --rule.")],
        },
        new("stats", "Show check durations and recurring findings.", (args, _) => StatsCommand.Run(args)),
        new("instructions", "Refresh the generated agent instructions.", (args, _) => InitCommand.Instruct(args)),
        new("hook", "Handle an agent's hook event from standard input.", (args, _) => HookCommand.Run(args))
        {
            Options = [new(HookCommand.Ahead, "", "Run the tests and mutants of the last commit in the background; see docs/workflow.md.")],
        },
        new("version", "Print the core and specification versions.", (_, _) => Guide.Version()),
    ];

    public static IReadOnlyList<CommandOption> AllOptions =>
        Global.Concat(Entries.SelectMany(entry => entry.Options)).DistinctBy(option => option.Name).ToList();
}
