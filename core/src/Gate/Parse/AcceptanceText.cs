using Gate.Model;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Gate.Parse;

/// <summary>Read each criterion explicitly. A malformed test must never become a review reminder.</summary>
internal static class AcceptanceText
{
    private static readonly IReadOnlyList<string> ScenarioFields = ["given", "when", "then"];

    public static IReadOnlyList<AcceptanceCriterion> Criteria(YamlMappingNode root)
    {
        if (!root.Children.TryGetValue("acceptance", out var value))
        {
            return [];
        }

        var criteria = value switch
        {
            YamlScalarNode scalar => [Criterion(scalar)],
            YamlSequenceNode list => list.Children.Select(Criterion).ToList(),
            _ => throw Invalid(value, "use a list of sentences or mappings with id, description and verification"),
        };
        var duplicate = criteria.Where(item => item.Id.Length > 0).GroupBy(item => item.Id).FirstOrDefault(group => group.Count() > 1);
        return duplicate is null ? criteria : throw Invalid(value, $"duplicate criterion id '{duplicate.Key}'");
    }

    /// <summary>The earlier checks a record ends. An entry that cannot be read must not look like a check that still counts.</summary>
    public static IReadOnlyList<ReplacedCheck> Replaced(YamlMappingNode root)
    {
        if (!root.Children.TryGetValue("replaces", out var value))
        {
            return [];
        }

        return value is YamlSequenceNode list ? list.Children.Select(Replacement).ToList()
            : throw Invalid(value, "`replaces` must be a list of mappings with check and because");
    }

    private static ReplacedCheck Replacement(YamlNode node)
    {
        if (node is not YamlMappingNode map)
        {
            throw Invalid(node, "each entry of `replaces` must be a mapping with check and because");
        }

        Fields(map, ["check", "because"]);
        return new ReplacedCheck(Required(map, "check"), Required(map, "because"));
    }

    private static AcceptanceCriterion Criterion(YamlNode node)
    {
        if (node is YamlScalarNode sentence)
        {
            return new AcceptanceCriterion("", Text(sentence, "sentence"), "human", "");
        }

        if (node is not YamlMappingNode map)
        {
            throw Invalid(node, "a criterion must be a sentence or a mapping");
        }

        var scenario = ScenarioFields.Append("assumes").Any(name => map.Children.ContainsKey(name));
        Fields(map, scenario ? ["id", .. ScenarioFields, "assumes", "verification"] : ["id", "description", "verification"]);
        var id = Required(map, "id");
        var description = scenario ? Scenario(map) : Required(map, "description");
        var verification = Yaml.Map(map, "verification");
        if (id.Any(char.IsWhiteSpace) || id.Any(char.IsControl) || verification.Children.Count == 0)
        {
            throw Invalid(map, "supply an id without whitespace and a verification mapping with type test or human");
        }

        var type = Required(verification, "type");
        return new AcceptanceCriterion(id, description, type, Command(verification, type)) { PassesBefore = PassesBefore(verification), IsScenario = scenario };
    }

    /// <summary>One sentence, so that prompts, summaries and the approval digest treat a scenario like any description.</summary>
    private static string Scenario(YamlMappingNode map)
    {
        var parts = ScenarioFields.Select(name => $"{name} {Required(map, name).Trim().TrimEnd('.')}");
        var assumed = map.Children.ContainsKey("assumes") ? $" Assumes: {Required(map, "assumes").Trim().TrimEnd('.')}." : "";
        return $"{string.Join(", ", parts)}.{assumed}";
    }

    private static string Command(YamlMappingNode verification, string type)
    {
        if (type == "human")
        {
            Fields(verification, ["type"]);
            return "";
        }

        if (type != "test")
        {
            throw Invalid(verification, $"unknown verification type '{type}'. Use test or human");
        }

        Fields(verification, ["type", "command", "before"]);
        var command = Required(verification, "command");
        return command.Any(char.IsControl) ? throw Invalid(verification, "command must be a single line with space-separated arguments") : command;
    }

    private static bool PassesBefore(YamlMappingNode verification)
    {
        if (!verification.Children.ContainsKey("before"))
        {
            return false;
        }

        return Required(verification, "before") switch
        {
            "pass" => true,
            "fail" => false,
            var other => throw Invalid(verification, $"unknown value '{other}' for before. Use fail (default) or pass"),
        };
    }

    private static void Fields(YamlMappingNode map, IReadOnlyList<string> allowed)
    {
        foreach (var key in map.Children.Keys)
        {
            if (key is not YamlScalarNode { Value: { } name } || !allowed.Contains(name))
            {
                throw Invalid(key, $"unexpected field '{key}'. Allowed fields are {string.Join(", ", allowed)}");
            }
        }
    }

    private static string Required(YamlMappingNode map, string field) =>
        map.Children.TryGetValue(field, out var value) && value is YamlScalarNode scalar
            ? Text(scalar, field)
            : throw Invalid(map, $"'{field}' must be a nonempty string");

    private static string Text(YamlScalarNode scalar, string field) =>
        string.IsNullOrWhiteSpace(scalar.Value) || scalar is { Style: ScalarStyle.Plain, Value: "~" or "null" or "Null" or "NULL" }
            ? throw Invalid(scalar, $"'{field}' must be a nonempty string")
            : scalar.Value;

    private static YamlException Invalid(YamlNode node, string reason) =>
        new(node.Start, node.End, $"change record acceptance: {reason}");
}
