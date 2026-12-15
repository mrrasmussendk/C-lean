using System.Text.Json;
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
    var selected = TestSelection.Reaching(snapshot, [new("src/main", 1, 1)]);
    Assert(selected.Names.SequenceEqual(["test"]), "complete reverse reachability selects test");
    var imports = testGraph with
    {
        Nodes = [.. testGraph.Nodes, new("x:p:src/main", "module", "core", "src/main"),
            new("x:p:tests/other", "module", "tests", "tests/other") { Test = true }],
        Edges = [.. testGraph.Edges, new("x:p:tests/other", "x:p:src/main", "import")],
    };
    var withImports = TestSelection.Reaching(snapshot with { Graph = imports }, [new("src/main", 1, 1)]);
    Assert(withImports.Names.SequenceEqual(selected.Names), "module imports preserve complete call-based test selection");
    var incomplete = TestSelection.Reaching(snapshot with { Graph = testGraph with { CallsComplete = false } }, [new("src/main", 1, 1)]);
    Assert(incomplete.Names.Count == 0 && incomplete.Reason.Contains("completeness"), "lost completeness expands to full suite");
    Assert(TestSelection.Reaching(snapshot, [new("deleted", 1, 1)]).Names.Count == 0, "unmapped changes fall back");
    Assert(TestSelection.Reaching(snapshot with { Graph = testGraph with { Edges = [.. testGraph.Edges, new(test.Id, "missing", "call")] } }, [new("src/main", 1, 1)]).Names.Count == 0, "dangling edge falls back");
    var report = SelectionText.Report([new("m", "src/main", "op", "replacement") { Line = 1 }], snapshot);
    Assert(JsonDocument.Parse(report).RootElement[0].GetProperty("reason").GetString() == selected.Reason, "selection report carries decision evidence");
}
Console.WriteLine($"{checks} assertions passed; seed={seed}; 200 generated cases");
