using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>Where a bench works: the repository, a throwaway checkout of it, and the directory its results go to.</summary>
internal sealed record Bench(string Root, string Tree, string Out);

/// <summary>Only nightly runs omit the line filter. An empty change selects zero mutants.</summary>
internal sealed record MutationScope(IReadOnlyList<LineRange>? Lines, Snapshot Head)
{
    public IReadOnlyList<FileMove> Moves { get; init; } = [];

    /// <summary>Per language, what settles a mutant. Null for the nightly run, which wants every killer of every mutant.</summary>
    public Func<string, Settling?> Settling { get; init; } = _ => null;
}

/// <summary>One language's turn on a bench: its test command and what it may mutate.</summary>
internal sealed record Turn(Bench Bench, string Language, string Command, MutationScope Scope)
{
    public string HitFile { get; init; } = "";
}

/// <summary>
/// Runs the project's own test command: for the suite, per mutant, and instrumented.
/// No mutation tool, coverage tool or tracing SDK is involved.
/// </summary>
internal static class TestBench
{
    private const int TailLines = 15;

    /// <summary>Collect the same unmodified suite evidence on both revisions, before any language rewrites the tree.</summary>
    public static void Measure(Bench bench, Config config)
    {
        foreach (var language in config.Tests.Commands.Keys)
        {
            var turn = Plain(bench, config, language);
            Setup(turn, config);
            Files.Write(Path.Combine(bench.Out, language, "tests.xml"), Suite(turn, ""));
        }
    }

    /// <summary>Installs what the tests need, for a checkout whose suite was not run this time.</summary>
    public static void Prepare(Bench bench, Config config)
    {
        foreach (var language in config.Tests.Commands.Keys)
        {
            Setup(Plain(bench, config, language), config);
        }
    }

    private static Turn Plain(Bench bench, Config config, string language) =>
        new(bench, language, config.Tests.Commands[language], new MutationScope([], Empty));

    /// <summary>
    /// The head of a change that is blocked already: the unmodified suite only. Results of an earlier check are
    /// removed, so that no later step can take them for this change's.
    /// </summary>
    public static void RunBlocked(Bench bench, Config config)
    {
        Measure(bench, config);
        foreach (var file in config.Tests.Commands.Keys.SelectMany(language => Mutated.Select(name => Path.Combine(bench.Out, language, name))))
        {
            Files.Remove(file);
        }
    }

    private static readonly IReadOnlyList<string> Mutated = ["mutation.json", "traces.json", "instrumented.xml", "selection.json"];

    public static readonly Snapshot Empty = new([], new Graph([], []), [])
    {
        HasMutationReport = false,
        Mutants = [],
        Tests = [],
        Traces = [],
    };

    /// <summary>The head of a change, or the whole code for the nightly run: suite, traces and the kill matrix.</summary>
    public static void RunHead(Bench bench, Config config, MutationScope scope)
    {
        Measure(bench, config);
        foreach (var language in config.Tests.Commands.Keys)
        {
            var turn = new Turn(bench, language, config.Tests.Commands[language], scope)
            {
                HitFile = config.Tests.IsolatedFiles.Contains(language) && !scope.Head.Graph.CallsComplete
                    ? Files.Absolute(Path.Combine(bench.Out, language, "switch-hits.jsonl")) : "",
            };
            var tests = Documents.Read(Path.Combine(bench.Out, language, "tests.xml"), InterchangeText.Tests);
            var sheet = Sheet(turn);
            var selected = TestSelection.ForMutants(scope.Head, sheet.Plans);
            var plans = Runnable(tests, selected);
            if (!sheet.Switched || plans.Count == 0)
            {
                Files.Write(Path.Combine(bench.Out, language, "selection.json"), SelectionText.Report(selected));
            }

            var results = sheet.Switched ? Switched(turn, plans, tests) : Rewritten(turn, plans, tests);
            Files.Write(Path.Combine(bench.Out, language, "mutation.json"), Mutation.Report(results, tests.Select(test => test.Name).ToList(), path => GitChange.Committed(bench.Tree, path)));
            Surroundings.PrintError($"c-lean: {language}: {results.Count} mutants, {results.Count(result => result.Status == Mutation.Survived)} survived{(sheet.Switched ? ", switched in one build" : "")}");
        }
    }

    /// <summary>
    /// The mutants are compiled into the checkout behind a switch. One instrumented build supplies the traces and
    /// the list of mutants any test reaches; then one test run per reached mutant, in parallel, without rebuilding.
    /// </summary>
    private static IReadOnlyList<MutantResult> Switched(Turn turn, IReadOnlyList<SelectedMutant> plans, IReadOnlyList<TestRun> tests)
    {
        var reachedFile = Files.Absolute(Path.Combine(turn.Bench.Out, turn.Language, "reached.txt"));
        Files.Write(reachedFile, "");
        if (turn.HitFile.Length > 0)
        {
            Files.Write(turn.HitFile, "");
        }

        var suite = TraceSuite(turn, reachedFile, tests);
        var ids = Files.Read(reachedFile).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var reached = ids.ToHashSet();
        var hits = turn.HitFile.Length == 0 ? [] : MutationText.Hits(Files.Read(turn.HitFile));
        var selected = IsolatedTests.Select(turn.Scope.Head.Graph, plans, new FileCoverage(ids, hits, tests, suite) 
        {
            WithImporters = turn.Scope.Lines is null,
            Changed = (turn.Scope.Lines ?? []).Select(line => line.Path).ToHashSet(),
        });
        var report = Path.Combine(turn.Bench.Out, turn.Language, "selection.json");
        if (selected.Count > 0)
        {
            Files.Write(report, SelectionText.Report(selected));
        }

        var run = new SwitchedRun(turn, reached, turn.Scope.Settling(turn.Language));
        var runs = MutationScheduler.Run(Path.Combine(turn.Bench.Out, turn.Language), selected, job => run.Execute(job, suite));
        if (!runs.Select(run => run.Item).SequenceEqual(selected))
        {
            Files.Write(report, SelectionText.Report(runs.Select(run => run.Item).ToList()));
        }

        return runs.Select(run => run.Result).ToList();
    }

    /// <summary>Each mutant is applied by replacing bytes of its file, one at a time; then the code is instrumented and the suite run once more.</summary>
    private static IReadOnlyList<MutantResult> Rewritten(Turn turn, IReadOnlyList<SelectedMutant> plans, IReadOnlyList<TestRun> tests)
    {
        var limit = Mutation.Limit(tests);
        var results = plans.Select(plan => Try(turn, plan, limit)).ToList();
        TraceSuite(turn, "", tests);
        return results;
    }

    /// <summary>While the suite is red every mutant would look killed, so none is run.</summary>
    private static IReadOnlyList<SelectedMutant> Runnable(IReadOnlyList<TestRun> suite, IReadOnlyList<SelectedMutant> plans) =>
        suite.Any(test => test.Failed) ? [] : plans;

    /// <summary>Keep trace timings separate. A green suite that fails only after rewriting cannot prove mutant kills.</summary>
    private static IReadOnlyList<TestRun> TraceSuite(Turn turn, string reachedFile, IReadOnlyList<TestRun> tests)
    {
        var edges = Instrument(turn);
        var output = Path.Combine(turn.Bench.Out, turn.Language);
        var path = Path.Combine(output, "instrumented.xml");
        Files.Write(path, Suite(turn, reachedFile));
        var traced = Documents.Read(path, InterchangeText.Tests);
        if (!tests.Any(test => test.Failed) && traced.Any(test => test.Failed))
        {
            throw new GateFailure($"The instrumented {turn.Language} suite failed despite a passing unmodified suite. See {path}.");
        }

        Files.Write(Path.Combine(output, "traces.json"), Traces.Otlp(Traces.Edges(Files.Read(edges))));
        return traced;
    }

    private static void Setup(Turn turn, Config config)
    {
        var command = config.Tests.Setup.GetValueOrDefault(turn.Language, "");
        var result = command.Length > 0 ? Processes.Run(new ProcessCall("sh", ["-c", command], turn.Bench.Tree)) : new ProcessResult(0, "", "");
        if (result.ExitCode != 0)
        {
            throw new GateFailure($"gate.yaml: `tests.setup.{turn.Language}` (`{command}`) failed with exit code {result.ExitCode} in a fresh checkout:\n      {Tail(result.Error + result.Output)}");
        }
    }

    /// <summary>A test failure belongs to C4. A command failure without a failed test is a tooling error.</summary>
    private static string Suite(Turn turn, string reachedFile)
    {
        var outcome = TestRunner.Run(turn, new TestCall(TestSelection.Everything, 0) { Reached = reachedFile });
        if (outcome.Junit.Length == 0)
        {
            throw new GateFailure($"gate.yaml: the test command `{turn.Command}` wrote no JUnit XML or TRX to the path in $GATE_JUNIT. It must run the tests and write their results there. Its output:\n      {Tail(outcome.Error)}");
        }

        if (outcome.ExitCode != 0 && !outcome.Tests.Any(test => test.Failed))
        {
            throw new GateFailure($"gate.yaml: the test command `{turn.Command}` exited with code {outcome.ExitCode} but $GATE_JUNIT reported no failed test. Check the test runner and its output:\n      {Tail(outcome.Error)}");
        }

        return outcome.Junit;
    }

    /// <summary>Asks the package for the mutants; with `--switch` a package that can also compiles them into the checkout.</summary>
    private static MutantSheet Sheet(Turn turn)
    {
        var bench = turn.Bench;
        var only = MutationLines.Arguments(turn);
        var arguments = new[] { "mutants", "--switch", "--root", bench.Tree, "--out", Files.Absolute(Path.Combine(bench.Out, turn.Language)) };
        NativeRunner.Run(new Analysis(bench.Root, bench.Tree, bench.Out), turn.Language, [.. arguments, .. Protected(bench.Root), .. only]);
        return Documents.Read(Path.Combine(bench.Out, turn.Language, "mutants.json"), MutationText.Sheet);
    }

    /// <summary>Instruments the checkout for this language and answers the file the observed edges are appended to.</summary>
    private static string Instrument(Turn turn)
    {
        var bench = turn.Bench;
        var edges = Files.Absolute(Path.Combine(bench.Out, turn.Language, Layout.TraceEdges));
        Files.Write(edges, "");
        NativeRunner.Run(new Analysis(bench.Root, bench.Tree, bench.Out), turn.Language, ["instrument", "--root", bench.Tree, .. Protected(bench.Root), "--trace-file", edges]);
        return edges;
    }

    private static MutantResult Try(Turn turn, SelectedMutant item, double limit)
    {
        var plan = item.Plan;
        var path = Path.Combine(turn.Bench.Tree, plan.File);
        var original = Files.ReadBytes(path);
        Files.WriteBytes(path, Mutation.Apply(original, plan));
        try
        {
            return TestRunner.Result(plan, TestRunner.Run(turn, new TestCall(item.Tests, limit)));
        }
        finally
        {
            Files.WriteBytes(path, original);
        }
    }

    private static IReadOnlyList<string> Protected(string root) =>
        ["--config", Files.Absolute(Path.Combine(root, Layout.Config)), "--architecture", Files.Absolute(Path.Combine(root, Layout.Architecture))];

    private static string Tail(string text) =>
        string.Join("\n      ", text.Trim().Split('\n').TakeLast(TailLines));
}
