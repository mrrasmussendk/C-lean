// C4 Test admission: names the tests that are closest to a surviving mutant.
using Gate.Model;

namespace Gate.Contracts;

/// <summary>
/// "Add a test" makes a suite grow. A survivor is covered already, so the usual remedy is a stronger assertion in a
/// test that is there. The call graph can miss tests, so the names are a hint and never a decision.
/// </summary>
internal sealed class NearbyTests(Snapshot head)
{
    private const int Shown = 3;

    private readonly ILookup<string, Unit> production = head.Units.Where(unit => !unit.Test).ToLookup(unit => unit.File);
    private readonly ILookup<string, string> users = head.Graph.Edges.Where(edge => edge.Kind is "call" or "construct").ToLookup(edge => edge.To, edge => edge.From);
    private readonly IReadOnlySet<string> tests = head.Graph.Nodes.Where(node => node.Test && node.Kind == "function").Select(node => node.Id).ToHashSet();

    public string Advice(Mutant mutant)
    {
        var names = Reaching(mutant);
        var more = names.Count > Shown ? $" and {names.Count - Shown} more" : "";
        return names.Count == 0 ? "Assert on the value or effect it changes in a test that covers the line, or add a test that fails for it"
            : $"Assert on the value or effect it changes in a test that reaches it ({string.Join(", ", names.Take(Shown))}{more}), or add a test that fails for it";
    }

    /// <summary>Callers first, then the callers of callers: the nearest tests say most about the line.</summary>
    private IReadOnlyList<string> Reaching(Mutant mutant)
    {
        var frontier = production[mutant.File].Where(unit => unit.StartLine <= mutant.Line && mutant.Line <= unit.EndLine).Select(unit => unit.Id).ToList();
        var seen = frontier.ToHashSet();
        var found = new List<string>();
        while (frontier.Count > 0)
        {
            frontier = frontier.SelectMany(id => users[id]).Where(seen.Add).Order(StringComparer.Ordinal).ToList();
            found.AddRange(frontier.Where(tests.Contains).Select(TestSelection.Name));
        }

        return found.Distinct().ToList();
    }
}
