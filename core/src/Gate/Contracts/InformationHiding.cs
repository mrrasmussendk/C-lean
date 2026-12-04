using Gate.Model;

namespace Gate.Contracts;

/// <summary>Dependencies may cross a declared component boundary only through its exported paths.</summary>
internal static class InformationHiding
{
    public static IReadOnlyList<Finding> Check(CheckInput input)
    {
        var graph = input.Revisions.Head.Graph;
        var nodes = graph.Nodes.GroupBy(node => node.Id).ToDictionary(group => group.Key, group => group.First());
        var components = input.Architecture.Components.ToDictionary(component => component.Name);
        return graph.Edges.Where(edge => nodes.ContainsKey(edge.From) && nodes.ContainsKey(edge.To))
            .Select(edge => (Edge: edge, From: nodes[edge.From], To: nodes[edge.To]))
            .Where(use => use.From.Component != use.To.Component && components.ContainsKey(use.To.Component))
            .Where(use => components[use.To.Component].Exports is { } exports && !Glob.MatchesAny(exports, use.To.File))
            .Select(use => Blocking.At("BOUNDARY.internal", new Location(use.From.File, use.From.Line), $"{use.From.Id} --{use.Edge.Kind}--> {use.To.Id} depends on internal file {use.To.File} in {use.To.Component}. Depend on an exported interface or move this collaboration inside the component."))
            .Distinct().ToList();
    }
}
