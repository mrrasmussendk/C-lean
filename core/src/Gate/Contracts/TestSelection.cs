// C4 Test selection: complete dependency evidence permits a subset; uncertainty runs the full suite.
using Gate.Model;

namespace Gate.Contracts;

/// <summary>The tests to run: their files and their fully qualified names. Both empty means every test.</summary>
internal sealed record Selection(IReadOnlyList<string> Files, IReadOnlyList<string> Names)
{
    public string Reason { get; init; } = "full suite requested";

    public IReadOnlyList<TestRun> Expected { get; init; } = [];

    /// <summary>The expected tests of each of the files, in the same order. Empty when the files cannot be run apart.</summary>
    public IReadOnlyList<IReadOnlyList<TestRun>> PerFile { get; init; } = [];
}

internal sealed record SelectedMutant(MutantPlan Plan, Selection Tests);

internal sealed class TestSelection
{
    public static readonly Selection Everything = new([], []);

    private readonly ILookup<string, Unit> production;
    private readonly IReadOnlySet<string> functions;
    private readonly ILookup<string, string> users;
    private readonly IReadOnlyList<Node> tests;
    private readonly bool ambiguous;

    private TestSelection(Snapshot head)
    {
        production = head.Units.Where(unit => !unit.Test).ToLookup(unit => unit.File);
        functions = head.Graph.Nodes.Where(node => !node.Test && node.Kind == "function").Select(node => node.Id).ToHashSet();
        users = head.Graph.Edges.Where(edge => edge.Kind is "call" or "construct").ToLookup(edge => edge.To, edge => edge.From);
        tests = head.Graph.Nodes.Where(node => node.Test && node.Kind == "function").ToList();
        ambiguous = AmbiguousTests(tests);
    }

    /// <summary>Validate and index the snapshot once, before scheduling any mutant runs.</summary>
    public static IReadOnlyList<SelectedMutant> ForMutants(Snapshot head, IReadOnlyList<MutantPlan> plans)
    {
        var problem = GraphProblem(head.Graph);
        if (problem.Length > 0)
        {
            var all = Everything with { Reason = problem };
            return plans.Select(plan => new SelectedMutant(plan, all)).ToList();
        }

        var index = new TestSelection(head);
        var selections = plans.Select(plan => (plan.File, plan.Line)).Distinct()
            .ToDictionary(site => site, site => index.Reaching(site.File, site.Line));
        return plans.Select(plan => new SelectedMutant(plan, selections[(plan.File, plan.Line)])).ToList();
    }

    private Selection Reaching(string file, int line)
    {
        var changed = production[file].Where(unit => unit.StartLine <= line && line <= unit.EndLine).Select(unit => unit.Id).ToList();
        if (line <= 0 || !changed.Any(functions.Contains))
        {
            return Everything with { Reason = "changed region is not fully mapped to a production unit (including deleted, configuration or test code)" };
        }

        if (ambiguous)
        {
            return Everything with { Reason = "test identifiers are missing or ambiguous" };
        }

        var reaching = Closure(changed, users);
        var selected = tests.Where(node => reaching.Contains(node.Id)).ToList();
        return selected.Count == 0 ? Everything with { Reason = "no reaching tests resolved" }
            : new Selection(selected.Select(node => node.File).Distinct().Order().ToList(), selected.Select(node => Name(node.Id)).Distinct().Order().ToList())
            {
                Reason = "complete call graph: reverse reachability from changed production units",
            };
    }

    private static string GraphProblem(Graph graph)
    {
        if (!graph.CallsComplete)
        {
            return "call graph completeness is not established (dynamic dispatch, callbacks or external code may be unresolved)";
        }

        var ids = graph.Nodes.Select(node => node.Id).ToHashSet();
        return graph.Nodes.Any(node => node.Id.Length == 0) || graph.Edges.Any(edge => edge.Kind is not ("call" or "construct" or "inherit" or "type_reference" or "import")) ? "invalid graph identifiers or dependency kind"
            : ids.Count != graph.Nodes.Count ? "duplicate symbol IDs"
            : graph.Edges.Any(edge => !ids.Contains(edge.From) || !ids.Contains(edge.To)) ? "unresolved dependency endpoint"
            : "";
    }

    private static bool AmbiguousTests(IReadOnlyList<Node> tests)
    {
        return tests.Any(test => test.File.Length == 0 || test.File.Any(char.IsWhiteSpace) || Name(test.Id).Length == 0 || Name(test.Id).Contains('|'))
            || tests.Select(test => Name(test.Id)).Distinct().Count() != tests.Count;
    }

    /// <summary>A symbol ID without its language, package and parameters.</summary>
    internal static string Name(string symbol) =>
        string.Join(':', symbol.Split('(')[0].Split(':').Skip(IdPrefixParts));

    private const int IdPrefixParts = 2;

    internal static IReadOnlySet<string> Closure(IReadOnlyList<string> start, ILookup<string, string> next)
    {
        var frontier = start.ToList();
        var seen = start.ToHashSet();
        while (frontier.Count > 0)
        {
            frontier = frontier.SelectMany(id => next[id]).Where(seen.Add).ToList();
        }

        return seen;
    }
}
