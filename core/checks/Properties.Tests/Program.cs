using System.Text.Json;
using Gate.Collect;
using Gate.Contracts;
using Gate.Model;
using Gate.Parse;
using Gate.Rules;

// Deterministic generated relations, with explicit anchors so a constant implementation cannot pass.
var seed = args.Length > 0 ? int.Parse(args[0]) : 20261204;
var random = new Random(seed);
var checks = 0;
var context = "anchors";
void Assert(bool holds, string relation)
{
    checks++;
    if (!holds) throw new Exception($"seed={seed}; case={context}; relation={relation}");
}
Snapshot Snapshot(Graph graph, IReadOnlyList<Unit>? units = null) => new([], graph, units ?? [])
{ HasMutationReport = false, Mutants = [], Tests = [], Traces = [] };
var pure = new ValueDomain("number", false, null, null, null);
ApiOperation Operation(ValueDomain input, ValueDomain output) => new("calculate", [new("amount", true, input)], output);
var narrow = pure with { Min = 0, Max = 100 };
Assert(ApiCompatibility.Compare(new([Operation(pure, narrow)], [Operation(narrow, pure)])).Count == 2, "stronger input and weaker output rejected");
Assert(ApiCompatibility.Compare(new([Operation(narrow, pure)], [Operation(pure, narrow)])).Count == 0, "variance direction");
var settings = ConfigText.Config("tests: {}\n");
CheckInput Input(Graph graph) => new(settings, new([new("core", ["src/**"], false, false) { Pure = true }], []), new([], []), new(Snapshot(graph), Snapshot(graph)))
{ Records = [], Protected = new(new HashSet<string>(), new HashSet<string>()) { Lock = [], Waivers = [], MutationIgnore = [] } };

Assert(TestCases.Function("tests.test_a.test_b[1-2.5]") == "tests.test_a.test_b", "a pytest row belongs to its function");
Assert(TestCases.Function("Ns.Tests.Adds(a: 1)") == "Ns.Tests.Adds", "an xUnit row belongs to its method");
Assert(TestCases.Function("price > adds (empty)") == "price > adds (empty)", "a title is not cut");
Mutant Killed(params string[] killers) => new("a.py", 1, "ArithmeticOperator", "Killed") { KilledBy = killers, Context = "" };
Assert(new KillMatrix([Killed("a"), Killed("b")], ["a", "b"]).CoveredBy("b") == "", "two mutants of one operator on one line are two faults");
for (var sample = 0; sample < 200; sample++)
{
    context = $"kills {sample}";
    string[] names = ["a", "b", "c", "d", "e"];
    var matrix = Enumerable.Range(0, random.Next(1, 6)).Select(_ => Killed(names.Where(_ => random.Next(2) == 0).ToArray())).ToList();
    var kills = new KillMatrix(matrix, names);
    var kept = names.Where(name => !kills.KillsNothing(name) && kills.CoveredBy(name).Length == 0).ToList();
    Assert(matrix.All(mutant => mutant.KilledBy.Count == 0 || mutant.KilledBy.Any(kept.Contains)), "dropping every covered test loses no sampled kill");
    Assert(names.Select(kills.CoveredBy).All(other => other.Length == 0 || kept.Contains(other)), "the test that is named is itself kept");
}

for (var sample = 0; sample < 200; sample++)
{
    var start = random.Next(-10000, 10000);
    var width = random.Next(1, 1000);
    var shift = random.Next(-1000, 1000);
    context = $"{sample}; start={start}; width={width}; shift={shift}";
    var small = pure with { Min = start, Max = start + width };
    var large = pure with { Min = start - width, Max = start + 2 * width };
    var larger = pure with { Min = start - 2 * width, Max = start + 3 * width };
    Assert(small.SubsetOf(large) && large.SubsetOf(larger) && small.SubsetOf(larger), "domain containment transitive");
    Assert(!large.SubsetOf(small), "proper containment direction");
    var api = new ApiRevision([Operation(small, large)], [Operation(large, small)]);
    Assert(ApiCompatibility.Compare(api).Count == 0, "compatible extension");
    Assert(ApiCompatibility.Compare(api with { Head = [.. api.Head, new("extra", [], small)] }).Count == 0, "adding operation preserves compatibility");
    Assert(ApiCompatibility.Compare(api with { Head = [] }).Count == 1, "removing published operation fails");
    Assert(!small.SubsetOf(small with { Min = start + 1 }), "stronger lower bound rejected");
    Assert(!(small with { Nullable = true }).SubsetOf(small), "nullability is in the domain");
    var fitness = new FitnessFunction("BOUND", "bound", Severities.Block, "unused") { Min = start, Max = start + width };
    var original = Fitness.Judged(new(fitness, start + width + 1));
    var translated = Fitness.Judged(new(fitness with { Min = start + shift, Max = start + width + shift }, start + width + 1 + shift));
    Assert(original.Severity == translated.Severity && original.Severity == Severities.Block, "fitness translation invariant");
    var equality = Fitness.Judged(new(fitness, start + width));
    Assert(equality.Severity == Severities.Report, "inclusive bound");
    var upper = fitness with { Id = "UPPER", Metric = "shared", Min = null, Max = start };
    var lower = fitness with { Id = "LOWER", Metric = "shared", Max = null, Min = start + width };
    Assert(PolicyConsistency.Intervals([upper, lower], []).Count == 1, "empty interval has witness");
    Assert(PolicyConsistency.Intervals([lower, upper], []).Count == 1, "policy order invariant");
    Assert(PolicyConsistency.Intervals([upper with { Max = start + width }, lower], []).Count == 0, "touching bounds satisfiable");
    Assert(PolicyConsistency.Intervals([upper with { Severity = Severities.Report }, lower], []).Count == 0, "advisory bound cannot contradict enforced policy");
    var ratchet = upper with { Ratchet = FitnessFunction.Up };
    Assert(PolicyConsistency.Intervals([ratchet], [new(ratchet, start) { Base = start + width }]).Count == 1, "ratchet versus fixed bound");

    var size = random.Next(2, 20);
    var nodes = Enumerable.Range(0, size).Select(i => new Node($"x:p:f{i}", "function", "core", "src/main") { EffectsComplete = true }).ToList();
    var edges = Enumerable.Range(1, size - 1).Select(i => new Edge(nodes[i - 1].Id, nodes[i].Id, "call")).ToList();
    edges.Add(new(nodes[^1].Id, nodes[0].Id, "call"));
    var paths = EffectAnalysis.Propagate([nodes[^1].Id], edges);
    Assert(paths.Count == size, "effects propagate through cycle to fixed point");
    Assert(EffectAnalysis.Propagate([nodes[^1].Id], edges.AsEnumerable().Reverse().ToList()).Keys.ToHashSet().SetEquals(paths.Keys), "graph order invariant");
    Assert(EffectAnalysis.Propagate([nodes[^1].Id], [.. edges, .. edges]).Keys.ToHashSet().SetEquals(paths.Keys), "duplicate edges idempotent");
    var graph = new Graph(nodes, edges) { CallsComplete = true };
    Assert(EffectAnalysis.Check(Input(graph)).Count == 0, "complete pure cycle");
    Assert(EffectAnalysis.Check(Input(graph with { Nodes = [.. nodes.SkipLast(1), nodes[^1] with { Effect = true }] })).Count == size, "known effect pollutes every cycle member");
    Assert(EffectAnalysis.Check(Input(graph with { Nodes = [.. nodes.SkipLast(1), nodes[^1] with { EffectsComplete = false }] })).All(f => f.Rule == "EFFECT.unknown"), "unknown propagates without asserting effects");

    var test = new Node("x:p:test", "function", "tests", "tests/test") { Test = true };
    var testGraph = graph with { Nodes = [.. nodes, test], Edges = [.. edges, new(test.Id, nodes[0].Id, "call")] };
    var unit = new Unit(nodes[0].Id, "src/main", "hash", []) { StartLine = 1, EndLine = 10 };
    var snapshot = Snapshot(testGraph, [unit]);
    var mutant = new MutantPlan("m", "src/main", "op", "replacement") { Line = 1 };
    var batch = TestSelection.ForMutants(snapshot, [mutant, mutant with { Id = "missing", File = "deleted" }, mutant with { Id = "other" }]);
    var selected = batch[0].Tests;
    Assert(selected.Names.SequenceEqual(["test"]), "complete reverse reachability selects test");
    Assert(batch[1].Tests.Names.Count == 0 && batch[1].Tests.Reason.Contains("mapped"), "unmapped changes fall back");
    Assert(batch[2].Plan.Id == "other" && batch[2].Tests.Names.SequenceEqual(selected.Names), "same-line mutants preserve order and selection");
    var imports = testGraph with
    {
        Nodes = [.. testGraph.Nodes, new("x:p:src/main", "module", "core", "src/main"),
            new("x:p:tests/other", "module", "tests", "tests/other") { Test = true }],
        Edges = [.. testGraph.Edges, new("x:p:tests/other", "x:p:src/main", "import")],
    };
    var withImports = TestSelection.ForMutants(snapshot with { Graph = imports }, [mutant])[0].Tests;
    Assert(withImports.Names.SequenceEqual(selected.Names), "module imports preserve complete call-based test selection");
    var incomplete = TestSelection.ForMutants(snapshot with { Graph = testGraph with { CallsComplete = false } }, [mutant])[0].Tests;
    Assert(incomplete.Names.Count == 0 && incomplete.Reason.Contains("completeness"), "lost completeness expands to full suite");
    var dangling = testGraph with { Edges = [.. testGraph.Edges, new(test.Id, "missing", "call")] };
    Assert(TestSelection.ForMutants(snapshot with { Graph = dangling }, [mutant])[0].Tests.Names.Count == 0, "dangling edge falls back");
    var ambiguous = testGraph with { Nodes = [.. testGraph.Nodes, test with { Id = "x:other:test" }] };
    var fallback = TestSelection.ForMutants(snapshot with { Graph = ambiguous }, [mutant])[0].Tests;
    Assert(fallback.Files.Count == 0 && fallback.Names.Count == 0 && fallback.Reason.Contains("ambiguous"), "duplicate test names require the full suite");
    var report = SelectionText.Report(batch);
    Assert(JsonDocument.Parse(report).RootElement[0].GetProperty("reason").GetString() == selected.Reason, "selection report carries decision evidence");
}
context = "isolated test files";
var modules = new Graph([
    new("source", "module", "app", "src/value.js"),
    new("a", "module", "tests", "a.js") { Test = true },
    new("b", "module", "tests", "b.js") { Test = true },
    new("c", "module", "tests", "c.js") { Test = true },
], []);
var suite = new[] { "a", "b", "c" }.Select(name => new TestRun(name, 0) { File = $"/repo/{name}.js" }).ToList();
var samplePlan = new MutantPlan("m", "src/value.js", "op", "-") { Line = 1 };
var full = TestSelection.ForMutants(Snapshot(modules), [samplePlan]);
var fileEvidence = new FileCoverage(["m", "m"], [new("m", "/repo", "/repo/a.js"), new("m", "/repo", "/repo/b.js")], suite, suite);
Selection SelectFiles(FileCoverage evidence) => IsolatedTests.Select(modules, full, evidence)[0].Tests;
Assert(SelectFiles(fileEvidence).Files.SequenceEqual(["a.js", "b.js"]), "both observed files must run");
Assert(SelectFiles(fileEvidence with { Hits = [fileEvidence.Hits[0]] }).Files.Count == 0, "missing repeated hit expands to full suite");
Assert(SelectFiles(fileEvidence with { Traced = suite.Skip(1).ToList() }).Files.Count == 0, "different traced inventory falls back");
Assert(SelectFiles(fileEvidence with { Hits = [fileEvidence.Hits[0], new("m", "/repo", "")] }).Files.Count == 0, "unattributed hit falls back");
Assert(SelectFiles(fileEvidence with { Hits = [fileEvidence.Hits[0], new("m", "/repo", "/else/b.js")] }).Files.Count == 0, "foreign entry falls back");
var alive = new SwitchHit("m", "/repo", "/repo/a.js") { Differs = false };
var unchanged = IsolatedTests.Select(modules, full, fileEvidence with { Hits = [alive, alive with { File = "/repo/b.js" }] })[0];
Assert(unchanged.Plan.Status == Mutation.Survived, "a mutant that never changes a value survives without a run");
Assert(SelectFiles(fileEvidence with { Hits = [alive, new("m", "/repo", "/repo/b.js")] }).Files.SequenceEqual(["b.js"]), "only files where the value changes run");
Assert(SelectFiles(fileEvidence with { Reached = ["m", "m", "m"], Hits = [alive, alive with { Differs = true }, alive with { File = "/repo/b.js" }] })
    .Files.SequenceEqual(["a.js"]), "a later difference counts");
Assert(IsolatedTests.Select(modules, full, fileEvidence with { Hits = [alive with { Differs = true }, new("m", "/repo", "/repo/b.js")], Changed = new HashSet<string> { "b.js" } })[0]
    .Tests.Files.SequenceEqual(["b.js", "a.js"]), "the test files of the change run first");
var foreign = IsolatedTests.Select(modules, full, fileEvidence with { Hits = [alive, alive with { File = "/repo/server.js" }] })[0];
Assert(foreign.Plan.Status.Length == 0 && foreign.Tests.Files.Count == 0, "a process of its own is no evidence");
Assert(IsolatedTests.Select(modules, full, fileEvidence with { Hits = [alive, alive with { File = "/repo/b.js" }], WithImporters = true })[0].Tests.Files.Count == 2,
    "the nightly run tests every file that reached the mutant");
Assert(MutationText.Hits("{\"id\":\"m\"}")[0].Differs && !MutationText.Hits("{\"id\":\"m\",\"differs\":false}")[0].Differs, "an adapter that does not say is not trusted");
Assert(MutationText.Hits("{\"id\":\"m\"}\n{").Count == 0, "partial hit record invalidates file evidence");
var missingModule = modules with { Edges = [new("b", "missing", "import")] };
Assert(SelectFiles(fileEvidence with { Traced = [suite[0] with { Seconds = 9 }, suite[1] with { Seconds = 1 }, suite[2]] }).Files
    .SequenceEqual(["b.js", "a.js"]), "quick files run first");
var core = modules with { Edges = [new("a", "source", "import"), new("b", "source", "import"), new("c", "source", "import")] };
var everyFile = IsolatedTests.Select(core, full, fileEvidence with { Reached = ["m"], Hits = [new("m", "/repo", "/repo/c.js")], WithImporters = true })[0].Tests;
Assert(IsolatedTests.Select(core, full, fileEvidence with { Reached = ["m"], Hits = [new("m", "/repo", "/repo/c.js")] })[0].Tests.Files.SequenceEqual(["c.js"]),
    "a file that imports the module and never reached the mutant is left to the nightly run");
Assert(everyFile.Files.SequenceEqual(["c.js", "a.js", "b.js"]), "a module every file imports is still run in batches, observed files first");
var parts = MutantBatches.Split(everyFile, 1);
Assert(parts.Select(part => part.Files.Count).SequenceEqual([1, 2]), "batches grow");
Assert(parts.SelectMany(part => part.Files).SequenceEqual(everyFile.Files) && parts.SelectMany(part => part.Expected).SequenceEqual(everyFile.Expected),
    "batches cover the selection exactly");
Assert(MutantBatches.Split(TestSelection.Everything, 1).Count == 1, "a full suite is one command");

// The decision C4 takes from a kill matrix that stops early must equal the one from the full matrix.
for (var sample = 0; sample < 500; sample++)
{
    context = $"settling {sample}";
    var names = Enumerable.Range(0, 6).Select(i => $"t{i}").ToList();
    var known = names.Where(_ => random.Next(2) == 0).Select(name => new TestRun(name, 0)).ToList();
    var after = names.Select(name => new TestRun(name, 0)).ToList();
    string Operator(int line) => line == 2 ? "ignored" : "op";
    var kills = Enumerable.Range(0, 8).Select(_ => names.Where(_ => random.Next(4) == 0).ToList()).ToList();
    foreach (var redundancy in new[] { "report", "warn", "block", "off" })
    {
        var policy = settings with { Tests = settings.Tests with { Redundancy = redundancy } };
        var settle = Settling.From(policy, known, [new MutantPattern("f", "ignored")]);
        // Every mutant runs the tests in an order of its own, one at a time. The third one is on the ignore list.
        List<string> Stopped(List<string> killing, int line)
        {
            var order = names.OrderBy(_ => random.Next()).ToList();
            var found = new List<string>();
            for (var at = 0; at < order.Count; at++)
            {
                if (killing.Contains(order[at])) found.Add(order[at]);
                if (at < order.Count - 1 && settle.By(found, after.Where(test => order.Skip(at + 1).Contains(test.Name)))) return found;
            }
            settle.Complete(new MutantPlan("m", "f", Operator(line), ""), found);
            return found;
        }
        IReadOnlyList<Finding> Judged(IEnumerable<List<string>> matrix) => C4TestAdmission.Check(new CheckInput(policy, new([], []),
            new([], [new LineRange("f", 1, 9)]), new(Snapshot(modules) with { Tests = known }, Snapshot(modules) with
            {
                HasMutationReport = true, Tests = after,
                Mutants = matrix.Select((by, line) => new Mutant("f", line + 1, Operator(line), by.Count > 0 ? Mutation.Killed : Mutation.Survived) { KilledBy = by }).ToList(),
            })) { Records = [], Protected = new(new HashSet<string>(), new HashSet<string>()) { Lock = [], Waivers = [], MutationIgnore = [new("f", "ignored")] } });
        Assert(Judged(kills).SequenceEqual(Judged(kills.Select(Stopped))), $"stopping early changes no finding with redundancy {redundancy}");
    }
}
context = "isolated test files";
Assert(Mutation.Limit([new("t", 2)]) == 40, "the timeout follows the tests of the run");
Assert(IsolatedTests.Select(missingModule, full, fileEvidence)[0].Tests.Files.Count == 0, "unresolved imports fall back");

context = "verified Git moves";
var patch = "diff --git a/old/a.py b/new/a.py\n--- a/old/a.py\n+++ b/new/a.py\n"
    + "@@ -1 +1 @@\n-x\n+++ b/other.py\n@@ -3 +3,0 @@\n-y\n@@ -8 +7,2 @@\n-z\n+a\n+b\n";
var renamed = ":100644 100644 abc def R095\0old/a.py\0new/a.py\0\0";
var move = GitText.Moves(renamed + patch).Single();
Assert(move.From == "old/a.py" && move.To == "new/a.py", "both paths survive NUL-delimited rename parsing");
Assert(move.Edits.SequenceEqual([new LineRange("new/a.py", 1, 1), new LineRange("new/a.py", 7, 8)]),
    "deletions add no lines and header-like source cannot redirect a hunk");
Assert(GitText.Moves(renamed).Count == 0, "unequal blobs without edits cannot narrow mutations");
Assert(GitText.Moves(renamed.Replace("def", "abc")).Single().Edits.Count == 0, "equal blobs need no hunk");
Assert(GitText.Moves(renamed.Replace("R095", "C095") + patch).Count == 0, "copies are new code");
Assert(GitText.Moves(renamed.Replace(":100644", ":120000") + patch).Count == 0, "symlink moves are ineligible");
Assert(GitText.Moves(renamed.Replace("old/a.py", "old/b.py") + patch).Count == 0, "edited renamed file falls back");
Assert(GitText.Moves("incomplete\0\0" + patch).Count == 0, "malformed metadata cannot reduce scope");

context = "switched mutation scheduling";
var hints = MutationText.Timings(MutationSchedule.Timings([("m", 4, Mutation.Killed), ("hang", 1, Mutation.Timeout)]));
var parallelFiles = new Selection(["a.js", "b.js", "c.js"], [])
{
    Expected = suite.Select(testRun => testRun with { Seconds = 1 }).ToList(),
};
var work = new SelectedMutant[] { full[0], new(samplePlan with { Id = "slow" }, parallelFiles),
    new(samplePlan with { Id = "hang" }, parallelFiles), new(samplePlan with { Id = "other" }, parallelFiles) };
var jobs = MutationSchedule.Order(work, hints, 8).ToList();
Assert(jobs.Select(job => job.Index).SequenceEqual([2, 0, 1, 3]), "timeouts first, longest next, original order for ties");
Assert(jobs.Select(job => job.Slots).SequenceEqual([3, 1, 3, 3]), "account for concurrent file runners");
Assert(MutationSchedule.Order(work, hints, 4).Last().Slots == 2, "leave capacity for a second command");
Assert(MutationSchedule.Order(work, hints, 1).All(job => job.Slots == 1), "serial budget always progresses");
Assert(MutationText.Timings("{").Count == 0 && MutationText.Timeouts("[").Count == 0, "truncated history is optional");
Assert(MutationText.Timings("""{"m":{"seconds":-1},"n":{"seconds":1e999},"o":{"seconds":"x"}}""").Count == 0,
    "negative, infinite and nonnumeric hints are ignored");
var oldReport = Mutation.Report([new(samplePlan, Mutation.Timeout, [])], [], _ => "");
Assert(double.IsPositiveInfinity(MutationText.Timeouts(oldReport)["m"]), "use the prior report on upgrade");

var seen = new int[work.Length];
var occupied = 0;
using var pair = new CountdownEvent(2);
MutationScheduler.Dispatch(jobs, 4, job =>
{
    if (Interlocked.Add(ref occupied, job.Slots) > 4) throw new Exception("processor budget exceeded");
    if (job.Index is 0 or 2)
    {
        pair.Signal();
        if (!pair.Wait(TimeSpan.FromSeconds(10))) throw new Exception("independent jobs failed to overlap");
    }
    Interlocked.Increment(ref seen[job.Index]);
    Interlocked.Add(ref occupied, -job.Slots);
});
Assert(seen.All(count => count == 1) && occupied == 0, "each job ran once and released its capacity");
Console.WriteLine($"{checks} assertions passed; seed={seed}; 200 generated cases");
