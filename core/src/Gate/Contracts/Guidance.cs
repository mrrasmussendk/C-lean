// Scoped guidance: what an agent is told when it first opens a file, instead of the whole model up front.
using Gate.Model;

namespace Gate.Contracts;

/// <summary>One piece of guidance and the name under which it is remembered as told.</summary>
internal sealed record Hint(string Name, string Text);

internal static class Guidance
{
    public static IReadOnlyList<Hint> For(Architecture architecture, IReadOnlyList<ChangeRecord> records, string path) =>
        [.. records.Select(Change), .. architecture.Components.Where(component => Glob.MatchesAny(component.Paths, path)).Select(component => About(architecture, component))];

    private static Hint About(Architecture architecture, Component component)
    {
        var allowed = architecture.Edges.Where(edge => edge.From == component.Name).Select(edge => edge.To).ToList();
        var callers = architecture.Edges.Where(edge => edge.To == component.Name).Select(edge => edge.From).ToList();
        return new Hint($"component {component.Name}", string.Join('\n',
            $"c-lean: this file belongs to component {Instructions.Component(component).TrimStart('-', ' ')}.",
            $"It may depend on: {Named(allowed)}. Used by: {Named(callers)}. Any other edge must be in the change record before you write it."));
    }

    public static Hint Change(ChangeRecord record) => new($"change {record.Id}", string.Join('\n',
        [
            $"c-lean: the change record of this branch is {record.Path} (reason: {Named(record.Reasons)}).",
            .. record.Acceptance.Select(criterion => $"- must: {C1ChangeRecord.Describe(criterion)}"),
            $"Edges it adds: {Edges(record.Delta.Add)}. Edges it removes: {Edges(record.Delta.Remove)}. Existing tests it may change: {Named(record.DeclaredTests)}.",
        ]));

    private static string Edges(IReadOnlyList<ComponentEdge> edges) =>
        Named(edges.Select(edge => $"{edge.From} -> {edge.To}").ToList());

    private static string Named(IReadOnlyList<string> names) => names.Count == 0 ? "none" : string.Join(", ", names);
}
