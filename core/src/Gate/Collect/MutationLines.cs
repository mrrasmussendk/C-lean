using System.Text.Json;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>Apply a narrower diff only to moves between production modules of the same adapter.</summary>
internal static class MutationLines
{
    public static IReadOnlyList<string> Arguments(Turn turn)
    {
        if (turn.Scope.Lines is null)
        {
            return [];
        }

        var lines = turn.Scope.Moves.Count == 0 ? turn.Scope.Lines : ForMoves(turn, turn.Scope.Lines);
        var path = Files.Absolute(Path.Combine(turn.Bench.Out, turn.Language, "lines.yaml"));
        Files.Write(path, lines.Count == 0 ? "lines: []\n" : "lines:\n" + string.Concat(lines.Select(Row)));
        return ["--lines", path];
    }

    private static string Row(LineRange range) =>
        $"  - {{path: \"{JsonEncodedText.Encode(range.Path)}\", start: {range.Start}, end: {range.End}}}\n";

    private static IReadOnlyList<LineRange> ForMoves(Turn turn, IReadOnlyList<LineRange> lines)
    {
        var before = Production(Path.Combine(turn.Bench.Root, Layout.BaseOut), turn.Language);
        var after = Production(turn.Bench.Out, turn.Language);
        var verified = turn.Scope.Moves.Where(move => before.Contains(move.From) && after.Contains(move.To))
            .ToDictionary(move => move.To);
        return lines.SelectMany(line => verified.TryGetValue(line.Path, out var move) ? move.Edits : [line]).ToList();
    }

    private static IReadOnlySet<string> Production(string directory, string language)
    {
        var graph = Documents.Read(Path.Combine(directory, language, "graph.json"), InterchangeText.Graph);
        return graph.Nodes.Where(node => node.Kind == "module").GroupBy(node => node.File)
            .Where(group => group.Count() == 1 && !group.First().Test)
            .Select(group => group.Key).ToHashSet();
    }
}
