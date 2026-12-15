// C4 Test selection: complete dependency evidence permits a subset; uncertainty runs the full suite.
using Gate.Model;

namespace Gate.Contracts;

/// <summary>The tests to run: their files and their fully qualified names. Both empty means every test.</summary>
internal sealed record Selection(IReadOnlyList<string> Files, IReadOnlyList<string> Names)
{
    public string Reason { get; init; } = "full suite requested";
}

internal static class TestSelection
{
    public static readonly Selection Everything = new([], []);

    /// <summary>The tests that reach, through calls, a production function overlapping the given lines.</summary>
    public static Selection Reaching(Snapshot head, IReadOnlyList<LineRange> lines)
    {
        var uncertainty = Uncertainty(head, lines);
        if (uncertainty.Length > 0)
        {
            return Everything with { Reason = uncertainty };
        }

        var changed = head.Units
            .Where(unit => !unit.Test && lines.Any(range => range.Path == unit.File && range.Start <= unit.EndLine && unit.StartLine <= range.End))
            .Select(unit => unit.Id)
            .ToList();
        var users = head.Graph.Edges.Where(edge => edge.Kind is "call" or "construct").ToLookup(edge => edge.To, edge => edge.From);
        var reaching = Closure(changed, users);
        var tests = head.Graph.Nodes.Where(node => node.Test && node.Kind == "function" && reaching.Contains(node.Id)).ToList();
        return tests.Count == 0 ? Everything with { Reason = "no reaching tests resolved" }
            : new Selection(tests.Select(node => node.File).Distinct().Order().ToList(), tests.Select(node => Name(node.Id)).Distinct().Order().ToList())
            {
                Reason = "complete call graph: reverse reachability from changed production units",
            };
    }

    private static string Uncertainty(Snapshot head, IReadOnlyList<LineRange> lines)
    {
        var problem = GraphProblem(head.Graph);
        return problem.Length > 0 ? problem
            : lines.Count == 0 ? "whole-repository run"
            : lines.Any(range => !Mapped(head, range)) ? "changed region is not fully mapped to a production unit (including deleted, configuration or test code)"
            : AmbiguousTests(head.Graph) ? "test identifiers are missing or ambiguous"
            : "";
    }

    private static string GraphProblem(Graph graph)
    {
        var ids = graph.Nodes.Select(node => node.Id).ToHashSet();
        return !graph.CallsComplete ? "call graph completeness is not established (dynamic dispatch, callbacks or external code may be unresolved)"
            : graph.Nodes.Any(node => node.Id.Length == 0) || graph.Edges.Any(edge => edge.Kind is not ("call" or "construct" or "inherit" or "type_reference" or "import")) ? "invalid graph identifiers or dependency kind"
            : ids.Count != graph.Nodes.Count ? "duplicate symbol IDs"
            : graph.Edges.Any(edge => !ids.Contains(edge.From) || !ids.Contains(edge.To)) ? "unresolved dependency endpoint"
            : "";
    }

    private static bool Mapped(Snapshot head, LineRange range) =>
        range.Start > 0 && range.End >= range.Start && head.Units.Any(unit => !unit.Test && unit.File == range.Path
            && unit.StartLine <= range.Start && unit.EndLine >= range.End
            && head.Graph.Nodes.Any(node => node.Id == unit.Id && node.Kind == "function" && !node.Test));

    private static bool AmbiguousTests(Graph graph)
    {
        var tests = graph.Nodes.Where(node => node.Test && node.Kind == "function").ToList();
        return tests.Any(test => test.File.Length == 0 || test.File.Any(char.IsWhiteSpace) || Name(test.Id).Length == 0 || Name(test.Id).Contains('|'))
            || tests.Select(test => Name(test.Id)).Distinct().Count() != tests.Count;
    }

    /// <summary>A symbol ID without its language, package and parameters.</summary>
    private static string Name(string symbol) =>
        string.Join(':', symbol.Split('(')[0].Split(':').Skip(IdPrefixParts));

    private const int IdPrefixParts = 2;

    private static IReadOnlySet<string> Closure(IReadOnlyList<string> start, ILookup<string, string> next)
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
