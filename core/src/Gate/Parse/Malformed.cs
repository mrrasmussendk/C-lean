using System.Text.Json;
using System.Xml;
using System.Text.RegularExpressions;
using Gate.Model;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Gate.Parse;

/// <summary>Says where and why a file the gate reads is wrong, in words a person can act on.</summary>
internal static class Malformed
{
    public static bool IsSyntax(Exception problem) =>
        problem is YamlException or JsonException or XmlException;

    /// <summary>`line:column: reason` for a file that does not parse.</summary>
    public static string Syntax(Exception problem) => problem switch
    {
        YamlException yaml => $"{yaml.Start.Line}:{yaml.Start.Column}: not valid YAML: {Reason((yaml.InnerException ?? yaml).Message)}",
        JsonException json => $"{json.LineNumber + 1}:{json.BytePositionInLine + 1}: not valid JSON: {Reason(json.Message)}",
        XmlException xml => $"{xml.LineNumber}:{xml.LinePosition}: not valid XML: {Reason(xml.Message)}",
        _ => problem.Message,
    };

    /// <summary>The parser's reason without the position it repeats and without a closing full stop.</summary>
    private static string Reason(string message) =>
        message.Split(" LineNumber:")[0].Split(" Line ")[0].TrimEnd(' ', '.');

    /// <summary>What is wrong with a gate.yaml that parses, each as `line: reason`.</summary>
    public static IReadOnlyList<string> Config(string text, IReadOnlySet<string> customIds)
    {
        var root = Yaml.Root(text);
        var languages = Yaml.Texts(root, "languages");
        var config = ConfigText.Config(text);
        var unknown = languages.Where(language => !Regex.IsMatch(language, "^[a-z][a-z0-9-]*$") ||
                (!LanguageFiles.BuiltIn.ContainsKey(language) && string.IsNullOrWhiteSpace(config.Commands.GetValueOrDefault(language))))
            .Select(language => $"{Line(root, "languages")}: language '{language}' needs a lowercase identifier and packages.{language}.command for its native adapter.");
        var missing = new[] { "spec", "languages", "implementers", "protected" }
            .Where(key => Yaml.Texts(root, key).Count == 0)
            .Select(key => $"1: `{key}` is missing or empty. Add it; `c-lean init` writes a complete example.");
        var approval = Yaml.Keys(root).Where(key => key == "require_human_approval" && Yaml.Text(root, key) is not ("true" or "false"))
            .Select(key => $"{Line(root, key)}: `{key}` must be true or false.");
        return [.. missing, .. approval, .. unknown, .. ExtensionShapes(Yaml.Map(root, "packages")), .. ExtensionProblems(config), .. TestProblems(Yaml.Map(root, "tests")), .. HookProblems(root), .. RuleProblems(Yaml.Map(root, "rules"), customIds)];
    }

    private static IEnumerable<string> ExtensionShapes(YamlMappingNode packages) =>
        Yaml.Keys(packages).Where(language => Yaml.Map(packages, language).Children
                .Any(pair => pair.Key is YamlScalarNode { Value: "extensions" } && !ExtensionList(pair.Value)))
            .Select(language => $"1: packages.{language}.extensions must be a nonempty suffix or list of suffixes; omit it for full checks only.");

    private static bool ExtensionList(YamlNode node) => node switch
    {
        YamlScalarNode scalar => !string.IsNullOrWhiteSpace(scalar.Value),
        YamlSequenceNode sequence => sequence.Children.Count > 0 && sequence.Children.All(child => child is YamlScalarNode scalar && !string.IsNullOrWhiteSpace(scalar.Value)),
        _ => false,
    };

    private static IEnumerable<string> ExtensionProblems(Config config)
    {
        var extensions = config.Languages.SelectMany(language => LanguageFiles.Extensions(config, language)
            .Select(extension => (language, extension))).ToList();
        return extensions.Where(use => !Regex.IsMatch(use.extension, @"^\.[a-zA-Z0-9]+$"))
            .Select(use => $"1: packages.{use.language}.extensions: '{use.extension}' must be a file suffix such as .rs.")
            .Concat(extensions.GroupBy(use => use.extension).Where(group => group.Select(use => use.language).Distinct().Count() > 1)
                .Select(group => $"1: extension '{group.Key}' belongs to more than one enabled language. Give each suffix one owner."));
    }

    /// <summary>What is wrong with an architecture.yaml that parses, each as `line: reason`.</summary>
    public static IReadOnlyList<string> Architecture(string text)
    {
        var root = Yaml.Root(text);
        var components = Yaml.Maps(root, "components");
        var names = components.Select(component => Yaml.Text(component, "name")).ToHashSet();
        var unnamed = components.Where(component => Yaml.Text(component, "name").Length == 0 || Yaml.Texts(component, "paths").Count == 0)
            .Select(component => $"{component.Start.Line}: a component needs a `name` and at least one glob in `paths`.");
        var dangling = Yaml.Maps(root, "edges")
            .SelectMany(edge => new[] { "from", "to" }.Select(end => (edge, end, name: Yaml.Text(edge, end))))
            .Where(use => !names.Contains(use.name))
            .Select(use => $"{use.edge.Start.Line}: edge `{use.end}: {use.name}` names a component that is not declared under `components`.");
        var empty = components.Count == 0 ? ["1: `components` is missing or empty. Declare at least one component."] : Array.Empty<string>();
        return [.. empty, .. unnamed, .. dangling,
            .. components.GroupBy(component => Yaml.Text(component, "name")).Where(group => group.Count() > 1).Select(group => $"1: duplicate component name {group.Key}."),
            .. components.SelectMany(ComponentProblems), .. StructureText.Problems(root)];
    }

    private static IEnumerable<string> HookProblems(YamlMappingNode root)
    {
        var hooks = Yaml.Map(root, "hooks");
        var keys = Yaml.Keys(hooks);
        if (keys.Contains("finish_attempts") && !Regex.IsMatch(Yaml.Text(hooks, "finish_attempts"), "^[0-9]{1,3}$"))
        {
            yield return $"{Line(hooks, "finish_attempts")}: hooks.finish_attempts must be a whole number from 0 (never hold the agent up) to 999.";
        }

        if (keys.Contains("ahead") && Yaml.Text(hooks, "ahead") is not ("true" or "false"))
        {
            yield return $"{Line(hooks, "ahead")}: hooks.ahead must be true or false.";
        }

        if (keys.Contains("guidance") && Yaml.Text(hooks, "guidance") is not (HookPolicy.Full or HookPolicy.Scoped))
        {
            yield return $"{Line(hooks, "guidance")}: hooks.guidance must be {HookPolicy.Full} or {HookPolicy.Scoped}.";
        }
    }

    private static IEnumerable<string> TestProblems(YamlMappingNode tests) =>
        new[] { "redundancy", "regression", "missing_report" }.Where(key => Yaml.Keys(tests).Contains(key) && !RuleText.Severities.Contains(Yaml.Text(tests, key)))
            .Select(key => $"1: tests.{key} must be block, warn, report or off.");

    private static IEnumerable<string> RuleProblems(YamlMappingNode rules, IReadOnlySet<string> customIds)
    {
        var registered = RuleTable.Entries.Select(entry => entry.Id)
            .Concat(customIds.Where(id => Regex.IsMatch(id, RuleText.IdForm))).ToHashSet();
        foreach (var id in Yaml.Keys(rules))
        {
            var setting = Yaml.Map(rules, id);
            if (!registered.Contains(id))
            {
                yield return $"{Line(rules, id)}: rules.{id} must name a registered rule. Remove this entry and run `c-lean rules` for the available IDs. Contracts C1 through C6 cannot be configured here.";
            }
            else if (Yaml.Keys(setting).Contains("severity") && !RuleText.Severities.Contains(Yaml.Text(setting, "severity")))
            {
                yield return $"{Line(setting, "severity")}: rules.{id}.severity must be block, warn, report or off.";
            }
        }
    }

    private static IEnumerable<string> ComponentProblems(YamlMappingNode component)
    {
        var name = Yaml.Text(component, "name");
        var flags = new[] { "effect", "pure", "boundary", "core_logic" }
            .Where(key => Yaml.Keys(component).Contains(key) && Yaml.Text(component, key) is not ("true" or "false"))
            .Select(key => $"1: component {name}.{key} must be true or false.");
        var invalidExports = component.Children.Any(pair => pair.Key is YamlScalarNode { Value: "exports" } &&
            pair.Value is not YamlSequenceNode) || component.Children.Any(pair => pair.Key is YamlScalarNode { Value: "exports" } &&
            pair.Value is YamlSequenceNode sequence && sequence.Children.Any(child => child is not YamlScalarNode scalar || string.IsNullOrWhiteSpace(scalar.Value)));
        return flags.Concat(invalidExports ? new[] { $"1: component {name}.exports must be a list of path globs; [] exports nothing." } : []);
    }

    private static long Line(YamlMappingNode root, string key) =>
        root.Children.Where(pair => pair.Key is YamlScalarNode scalar && scalar.Value == key).Select(pair => pair.Key.Start.Line).FirstOrDefault(1);
}
