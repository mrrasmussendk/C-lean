// C3 Trace check: an edge observed at run time that the model does not allow blocks.
using Gate.Model;

namespace Gate.Contracts;

internal static class C3TraceCheck
{
    private const string Model = "architecture.yaml";

    private sealed record Call(ComponentEdge Edge, string Parent, string Child);

    public static IReadOnlyList<Finding> Check(CheckInput input)
    {
        var observed = input.Revisions.Head.Traces.SelectMany(Observed).DistinctBy(call => call.Edge).ToList();
        var allowed = input.Architecture.Edges.ToHashSet();
        var violations = observed.Where(call => !allowed.Contains(call.Edge)).Select(Violation);
        var unexercised = observed.Count == 0 ? [] : allowed.Except(observed.Select(call => call.Edge)).Select(Unexercised);
        return [.. violations, .. unexercised];
    }

    private static IEnumerable<Call> Observed(Trace trace)
    {
        var byId = trace.Spans.GroupBy(span => span.Id).ToDictionary(group => group.Key, group => group.First());
        foreach (var child in trace.Spans)
        {
            var parent = Caller(byId, child);
            if (parent is not null && child.Component.Length > 0 && parent.Component != child.Component)
            {
                yield return new Call(new ComponentEdge(parent.Component, child.Component), parent.Id, child.Id);
            }
        }
    }

    /// <summary>
    /// The nearest span above this one that names its component.
    /// A span without a component, as a library writes, must not hide the call that passes through it.
    /// </summary>
    private static Span? Caller(IReadOnlyDictionary<string, Span> byId, Span span)
    {
        var seen = new HashSet<string> { span.Id };
        for (var parent = byId.GetValueOrDefault(span.Parent); parent is not null && seen.Add(parent.Id); parent = byId.GetValueOrDefault(parent.Parent))
        {
            if (parent.Component.Length > 0)
            {
                return parent;
            }
        }

        return null;
    }

    private static Finding Violation(Call call)
    {
        var edge = call.Edge;
        var example = $"span {call.Parent} in {edge.From} is above span {call.Child} in {edge.To}";
        return Blocking.At("C3.edge", new Location(Model, 0),
            $"a traced call goes {edge.From} -> {edge.To} and `edges` in {Model} does not allow it ({example}). "
            + "The static graph misses calls through dependency injection, reflection and messaging; remove the dependency or have the model changed.");
    }

    private static Finding Unexercised(ComponentEdge edge) =>
        new("C3.unexercised", Severities.Report, new Location(Model, 0), $"C3.unexercised: no traced test exercises allowed edge {edge.From} -> {edge.To}. Add an integration test that crosses it.")
        {
            Fingerprint = $"C3.unexercised|{edge.From}|{edge.To}",
        };
}
