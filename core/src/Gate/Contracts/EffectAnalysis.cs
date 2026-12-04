using Gate.Model;

namespace Gate.Contracts;

/// <summary>A finite, monotone may-effect analysis over calls. Missing evidence is unknown, never pure.</summary>
internal static class EffectAnalysis
{
    public static IReadOnlyList<Finding> Check(CheckInput input)
    {
        var graph = input.Revisions.Head.Graph;
        var nodes = graph.Nodes.GroupBy(node => node.Id).ToDictionary(group => group.Key, group => group.First());
        var calls = graph.Edges.Where(edge => edge.Kind is "call" or "construct").ToList();
        var effects = Propagate(graph.Nodes.Where(node => node.Effect).Select(node => node.Id), calls);
        var uncertain = graph.Nodes.Where(node => node.Kind == "function" && !node.EffectsComplete).Select(node => node.Id)
            .Concat(calls.Where(edge => !nodes.ContainsKey(edge.To) || nodes[edge.To].Kind != "function").Select(edge => edge.From))
            .Concat(graph.Nodes.GroupBy(node => node.Id).Where(group => group.Count() > 1).Select(group => group.Key));
        var unknown = Propagate(uncertain, calls);
        var pure = input.Architecture.Components.Where(component => component.Pure).Select(component => component.Name).ToHashSet();
        return graph.Nodes.Where(node => node.Kind == "function" && !node.Test && pure.Contains(node.Component))
            .SelectMany(node => Findings(node, effects, unknown)).ToList();
    }

    /// <summary>Reverse reachability is the least fixed point; each witness terminates at the first discovered seed.</summary>
    public static IReadOnlyDictionary<string, string> Propagate(IEnumerable<string> seeds, IReadOnlyList<Edge> calls)
    {
        var users = calls.ToLookup(edge => edge.To, edge => edge.From);
        var paths = seeds.Distinct().Order().ToDictionary(id => id, id => id);
        var queue = new Queue<string>(paths.Keys);
        while (queue.TryDequeue(out var target))
        {
            foreach (var caller in users[target].Order())
            {
                if (paths.TryAdd(caller, $"{caller} -> {paths[target]}"))
                {
                    queue.Enqueue(caller);
                }
            }
        }

        return paths;
    }

    private static IEnumerable<Finding> Findings(Node node, IReadOnlyDictionary<string, string> effects, IReadOnlyDictionary<string, string> unknown) =>
        effects.TryGetValue(node.Id, out var effect)
            ? [Blocking.At("EFFECT.transitive", new Location(node.File, node.Line), $"pure component {node.Component} reaches an effect: {effect}. Move the effect to a caller outside the pure component.")]
            : unknown.TryGetValue(node.Id, out var unresolved)
                ? [Blocking.At("EFFECT.unknown", new Location(node.File, node.Line), $"purity of {node.Id} is unproved: {unresolved}. Supply complete call/effect evidence, or remove the unsupported pure declaration.")]
                : [];
}
