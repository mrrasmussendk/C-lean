using Gate.Model;

namespace Gate.Parse;

/// <summary>A conflict record under conflicts/.</summary>
internal static class ConflictText
{
    public static Conflict Conflict(string text)
    {
        var root = Yaml.Root(text);
        return new Conflict(Yaml.Text(root, "rule"), Yaml.Text(root, "file"));
    }

    public static string Record(Conflict conflict, string day, string reason)
    {
        var scope = conflict.Rule.Length == 0 ? "" : $"rule: {Quoted(conflict.Rule)}\nfile: {Quoted(conflict.File)}\n";
        return $"filed: {day}\n{scope}conflict: {Quoted(reason)}\n";
    }

    /// <summary>Single quotes: inside them a backslash or a double quote in the reason is only text.</summary>
    private static string Quoted(string value) => $"'{value.ReplaceLineEndings(" ").Replace("'", "''")}'";
}
