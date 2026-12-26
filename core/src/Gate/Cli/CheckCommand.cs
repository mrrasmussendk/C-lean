using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Cli;

/// <summary>`c-lean check`: collect, run the stages, decide the exit code.</summary>
internal static class CheckCommand
{
    public const string KeepGoing = "--keep-going";

    public static int Run(IReadOnlyList<string> arguments)
    {
        if (Options.Value(arguments, FileCheck.Option, "").Length > 0)
        {
            return FileCheck.Run(arguments);
        }

        return Options.Has(arguments, Report.JsonOption) ? ForPrograms(arguments) : ForPeople(arguments);
    }

    private static int ForPeople(IReadOnlyList<string> arguments)
    {
        var decision = Decide(arguments);
        Print(Options.Value(arguments, Options.RootOption, Options.Here), decision);
        return decision.ExitCode;
    }

    /// <summary>A program gets one JSON object on standard output however the check ends, also when the gate itself fails.</summary>
    private static int ForPrograms(IReadOnlyList<string> arguments)
    {
        try
        {
            var decision = Decide(arguments);
            Surroundings.Print(Report.Json(Options.Value(arguments, Options.RootOption, Options.Here), decision, Stats.Full, []));
            return decision.ExitCode;
        }
        catch (ReviewDenied denied)
        {
            var finding = Blocking.At("C1.review", new Location(C1ChangeRecord.Directory, 0), denied.Message);
            Surroundings.Print(Report.Json(Options.Value(arguments, Options.RootOption, Options.Here), new Decision(C6Hardening.Blocked, [finding]), Stats.Full, []));
            return C6Hardening.Blocked;
        }
        catch (GateFailure failure)
        {
            Surroundings.Print(Report.JsonFailure(failure.Message, Stats.Full));
            return C6Hardening.GateFailed;
        }
    }

    private static Decision Decide(IReadOnlyList<string> arguments)
    {
        var stage = Options.Value(arguments, "--stage", Stages.All);
        if (stage != Stages.All && Stages.Named.All(named => named.Name != stage))
        {
            throw new GateFailure($"--stage {stage}: there is no such stage. Stages are {string.Join(", ", Stages.Named.Select(named => named.Name))}.");
        }

        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var started = Surroundings.Seconds();
        var decision = stage == "structure" ? Structure(root) : Evaluate(Collect(arguments), stage);
        if (!Options.Has(arguments, "--offline"))
        {
            CheckLog.Write(root, new Measured(Stats.Full, Surroundings.Seconds() - started, decision.ExitCode) { Context = Caller.FromEnvironment() }, decision.Findings);
        }

        return decision;
    }

    private static Decision Evaluate(CheckInput input, string stage) =>
        C6Hardening.Decide(input.Protected, input.Change, Settings.Enforced(input.Config, Stages.Run(input, stage)));

    /// <summary>Quick working-tree feedback without a base checkout, adapters or test commands.</summary>
    private static Decision Structure(string root)
    {
        var config = InputReader.Config(root);
        var architecture = InputReader.Architecture(root);
        if (architecture.Structure.All(rule => rule.Severity == Severities.Off))
        {
            Surroundings.PrintError("c-lean: no active structure rules. Add a structure list to architecture.yaml to check project layout.");
        }

        var paths = ProjectFiles.Inventory(root, config, architecture, "");
        return C6Hardening.Decide(InputReader.Protected(root), new([], []), ProjectStructure.Check(architecture.Structure, paths));
    }

    /// <summary>With --offline the interchange files and .gate/changeset.yaml are taken as they are.</summary>
    public static CheckInput Collect(IReadOnlyList<string> arguments)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var stage = Options.Value(arguments, "--stage", Stages.All);
        var config = InputReader.Config(root);
        if (Options.Has(arguments, "--offline"))
        {
            if (stage is Stages.All or "rules" && config.Approvals is not null)
            {
                throw new GateFailure("Verified approvals require an online GitHub review check. Run without --offline.");
            }

            return Input(root, InputReader.Read(root, InputReader.OfflineChange(root), ("", ""), config), "", stage);
        }

        var baseRef = Options.Value(arguments, "--base", "origin/main");
        var mergeBase = GitChange.MergeBase(root, baseRef);
        var change = GitChange.Read(root, mergeBase) with { History = History(root, mergeBase) };
        var reviewed = stage is Stages.All or "rules" ? GitHubReviews.Require(root, baseRef, change, config) : null;

        var effective = reviewed is null ? config : config with { RequireHumanApproval = true };
        var early = stage == Stages.All && !Options.Has(arguments, KeepGoing);
        var checkedOut = CheckRevisions(root, mergeBase, effective, new Examination(change, early));
        GitHubReviews.CheckRevision(root, reviewed);
        var read = InputReader.Read(root, change, checkedOut.Trees, effective) with { BlockedBefore = checkedOut.Blocked };
        var input = Input(root, read, checkedOut.Trees.Base, stage);
        GitHubReviews.CheckRevision(root, reviewed);
        return input;
    }

    /// <summary>The change, and whether a change that is blocked already may skip its mutants.</summary>
    private sealed record Examination(ChangeSet Change, bool StopEarly);

    private static ((string Base, string Head) Trees, IReadOnlyList<string> Blocked) CheckRevisions(string root, string mergeBase, Config config, Examination examined)
    {
        var trees = (Base: GitChange.Tree(root, "base", mergeBase), Head: GitChange.Tree(root, "head", "HEAD"));
        var analysis = Task.Run(() => NativeRunner.AnalyzeBase(root, config, trees.Base));
        var before = MeasureBase(analysis, new Bench(root, trees.Base, Path.Combine(root, Layout.BaseOut)), config);
        RegressionRun.Forget(root, config);
        NativeRunner.AnalyzeHead(root, config);
        analysis.GetAwaiter().GetResult();
        var bench = new Bench(root, trees.Head, Path.Combine(root, Layout.HeadOut));
        var blocked = examined.StopEarly && config.Tests.Commands.Count > 0 ? BlockedBy(root, examined.Change, trees, config) : [];
        if (blocked.Count > 0)
        {
            Surroundings.PrintError($"c-lean: {string.Join(", ", blocked)} already blocks the change; its mutants are not run ({KeepGoing} runs them)");
            TestBench.RunBlocked(bench, config);
        }
        else
        {
            TestBench.RunHead(bench, config, Scope(root, mergeBase, config, examined.Change) with
            {
                Settling = language => Settled(root, config, before, language),
            });
        }

        before.GetAwaiter().GetResult();
        if (blocked.Count == 0 && RegressionTests.Wanted(config, InputReader.Records(root, examined.Change, trees), examined.Change))
        {
            RegressionRun.Run(new Bench(root, trees.Base, Path.Combine(root, Layout.BaseOut)), trees.Head, config, RegressionTests.Edited(config, examined.Change));
        }

        return (trees, blocked);
    }

    private static MutationScope Scope(string root, string mergeBase, Config config, ChangeSet change) =>
        new(change.Lines, SnapshotReader.Read(Path.Combine(root, Layout.HeadOut), config.Languages))
        {
            Moves = config.Tests.Commands.Count > 0 && change.Lines.Any(line => line.Start == 1) ? GitChange.Moves(root, mergeBase) : [],
        };

    /// <summary>The rules that stop the merge whatever the tests say. No baseline or acknowledgement excuses them.</summary>
    private static IReadOnlyList<string> BlockedBy(string root, ChangeSet change, (string Base, string Head) trees, Config config)
    {
        var read = InputReader.Read(root, change, trees, config);
        var input = read with { ProjectPaths = ProjectFiles.Inventory(root, config, read.Architecture, "HEAD") };
        return C6Hardening.Weighed(input.Protected, Settings.Enforced(config, Stages.BeforeTests(input)))
            .Where(C6Hardening.Stops).Select(finding => finding.Rule).Distinct().ToList();
    }

    /// <summary>Which tests the base already had is known only once its suite has run.</summary>
    private static Settling Settled(string root, Config config, Task before, string language)
    {
        before.GetAwaiter().GetResult();
        return Settling.From(config, Documents.Read(Path.Combine(root, Layout.BaseOut, language, "tests.xml"), Parse.InterchangeText.Tests), InputReader.Protected(root).MutationIgnore);
    }

    /// <summary>Collect repository extensions only for the stages that consume them.</summary>
    private static CheckInput Input(string root, CheckInput input, string baseTree, string stage)
    {
        var change = input.Change;
        return input with
        {
            ProjectPaths = stage == Stages.All ? ProjectFiles.Inventory(root, input.Config, input.Architecture, baseTree.Length == 0 ? "" : "HEAD") : [],
            Acceptance = stage is Stages.All or "rules" ? AcceptanceFiles.Evidence(root, input) : [],
            Behavior = stage is Stages.All or "contracts" ? ContractFiles.Evidence(root) : [],
            Policies = stage is Stages.All or "policy" ? FitnessFiles.Load(root) : [],
            Api = stage is Stages.All or "compatibility" ? ApiFiles.Read(root, baseTree) : new([], []),
            Custom = stage is Stages.All or "rules" ? RuleFiles.Evidence(root, input.Config, change) : [],
            Fitness = stage is Stages.All or "fitness" ? FitnessFiles.Evidence(root, baseTree, change) : [],
        };
    }

    /// <summary>The base is analyzed and its suite run while the head is being worked on.</summary>
    private static async Task MeasureBase(Task analysis, Bench bench, Config config)
    {
        await analysis;
        TestBench.Measure(bench, config);
    }

    private static IReadOnlyList<PastChange> History(string root, string mergeBase)
    {
        var window = GitChange.Window(root, mergeBase);
        var records = window.SelectMany(commit => commit.Paths)
            .Where(path => path.StartsWith(C1ChangeRecord.Directory) && Files.Exists(Path.Combine(root, path)))
            .Distinct()
            .ToDictionary(path => path, path => Documents.Read(Path.Combine(root, path), text => Parse.ChangeText.Record(path, text)));
        return Responsibility.History(window, records);
    }

    private static void Print(string root, Decision decision)
    {
        foreach (var line in Report.Lines(root, decision.Findings))
        {
            Surroundings.Print(line);
        }

        foreach (var line in Surroundings.Watched() ? Picture(decision.ExitCode) : [])
        {
            Surroundings.Print(line);
        }

        Surroundings.Print($"c-lean: exit {decision.ExitCode} ({Report.Counts(decision.Findings)}){Meaning(decision.ExitCode)}");
    }

    private static IReadOnlyList<string> Picture(int exitCode) =>
        exitCode == C6Hardening.Passed ? Art.Passed(Guide.Pen(), "the change may merge")
        : exitCode == C6Hardening.ConflictFiled ? Art.Stopped(Guide.Pen(), "a conflict waits for a human")
        : Art.Stopped(Guide.Pen(), "the change cannot merge yet");

    private static string Meaning(int exitCode) =>
        exitCode == C6Hardening.Blocked ? ": the change cannot merge until every block and unacknowledged warn above is resolved"
        : exitCode == C6Hardening.ConflictFiled ? ": a conflict is filed; the change waits for a human"
        : "";
}
