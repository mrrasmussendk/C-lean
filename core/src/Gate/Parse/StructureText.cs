using Gate.Model;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Gate.Parse;

/// <summary>Optional directory contracts in architecture.yaml. Reject misspelled restrictions.</summary>
internal static class StructureText
{
    public static StructureRule Rule(YamlMappingNode map)
    {
        var severity = Yaml.Text(map, "severity");
        return new StructureRule(Yaml.Text(map, "path").TrimEnd('/'), Yaml.Texts(map, "required"), Yaml.Texts(map, "allowed"),
            severity.Length == 0 ? Severities.Block : Severities.Named(severity))
        {
            AdditionalFiles = !Yaml.Keys(map).Contains("allowed") && Yaml.Text(map, "additional_files") != "false",
        };
    }

    public static IEnumerable<string> Problems(YamlMappingNode root)
    {
        if (!root.Children.TryGetValue("structure", out var node))
        {
            return [];
        }

        return node is YamlSequenceNode list
            ? list.Children.SelectMany(Entry)
            : [$"{node.Start.Line}: structure must be a list of directory rules. Omit it or use [] to disable."];
    }

    private static IEnumerable<string> Entry(YamlNode node)
    {
        var prefix = $"{node.Start.Line}: structure";
        if (node is not YamlMappingNode map)
        {
            return [$"{prefix} entries must be mappings with a path."];
        }

        var rule = Rule(map);
        var problems = new[]
        {
            !map.Children.TryGetValue("path", out var path) || (path is not YamlScalarNode { Value: "." or "./" } && !Valid(path))
                ? "path must be a relative directory glob or '.' for the root." : "",
            rule.Required.Count == 0 && rule.AdditionalFiles ? "needs required entries, allowed, or additional_files: false." : "",
            Yaml.Keys(map).Contains("allowed") && Yaml.Flag(map, "additional_files") ? "allowed conflicts with additional_files: true." : "",
        };
        return problems.Where(problem => problem.Length > 0).Select(problem => $"{prefix} {problem}")
            .Concat(map.Children.SelectMany(pair => Field(pair.Key, pair.Value)));
    }

    private static IEnumerable<string> Field(YamlNode key, YamlNode value)
    {
        var name = (key as YamlScalarNode)?.Value;
        var problem = name switch
        {
            "path" => "",
            "required" or "allowed" => value is YamlSequenceNode list && list.Children.All(Valid)
                ? "" : "must be a list of relative file globs or directory globs ending in '/'.",
            "additional_files" => value is YamlScalarNode { Value: "true" or "false" } ? "" : "must be true or false.",
            "severity" => value is YamlScalarNode severity && RuleText.Severities.Contains(severity.Value ?? "")
                ? "" : "must be block, warn, report or off.",
            _ => "is unknown. Use path, required, allowed, additional_files or severity.",
        };
        return problem.Length == 0 ? [] : [$"{key.Start.Line}: structure.{name} {problem}"];
    }

    private static bool Valid(YamlNode node)
    {
        if (node is not YamlScalarNode { Value: string path } scalar ||
            scalar.Style == ScalarStyle.Plain && (path == "~" || path.Equals("null", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return !path.Contains('\\') && !path.Contains(':') && !path.Contains("//")
            && path.TrimEnd('/').Split('/').All(part => !string.IsNullOrWhiteSpace(part) && part is not ("." or ".."));
    }
}
