using Gate.Model;
using YamlDotNet.RepresentationModel;

namespace Gate.Parse;

/// <summary>gate.yaml and architecture.yaml.</summary>
internal static class ConfigText
{
    private const int DefaultVotes = 5;

    public static Config Config(string text)
    {
        var root = Yaml.Root(text);
        var approvals = ReviewText.Policy(root);
        return new Config(Yaml.Text(root, "spec"), Yaml.Texts(root, "languages"), Yaml.Texts(root, "implementers"), Rules(root), Yaml.Texts(root, "protected").Append(IgnoreFile).Distinct().ToList())
        {
            RequireHumanApproval = approvals is not null || Yaml.Flag(root, "require_human_approval"),
            Tests = Tests(Yaml.Map(root, "tests")),
            Judge = Judge(Yaml.Map(root, "judge")),
            Approvals = approvals,
            Hooks = Hooks(Yaml.Map(root, "hooks")),
            Commands = Commands(Yaml.Map(root, "packages")),
            Extensions = Extensions(Yaml.Map(root, "packages")),
            TestPaths = Yaml.Texts(Yaml.Map(root, "paths"), "tests"),
            Excluded = Yaml.Texts(Yaml.Map(root, "paths"), "excluded"),
        };
    }

    public static Architecture Architecture(string text)
    {
        var root = Yaml.Root(text);
        var components = Yaml.Maps(root, "components").Select(Component).ToList();
        return new Architecture(components, Edges(root, "edges"))
        {
            Structure = Yaml.Maps(root, "structure").Select(StructureText.Rule).ToList(),
        };
    }

    public static IReadOnlyList<ComponentEdge> Edges(YamlMappingNode map, string key) =>
        Yaml.Maps(map, key).Select(edge => new ComponentEdge(Yaml.Text(edge, "from"), Yaml.Text(edge, "to"))).ToList();

    private static Component Component(YamlMappingNode map) =>
        new(Yaml.Text(map, "name"), Yaml.Texts(map, "paths"), Yaml.Flag(map, "effect"), Yaml.Flag(map, "boundary"))
        {
            CoreLogic = Yaml.Flag(map, "core_logic"),
            Pure = Yaml.Flag(map, "pure"),
            Exports = Yaml.Keys(map).Contains("exports") ? Yaml.Texts(map, "exports") : null,
        };

    private static IReadOnlyDictionary<string, RuleSetting> Rules(YamlMappingNode root)
    {
        var rules = Yaml.Map(root, "rules");
        return Yaml.Keys(rules).ToDictionary(id => id, id => Rule(Yaml.Map(rules, id)));
    }

    private static RuleSetting Rule(YamlMappingNode map) =>
        new(Yaml.Number(map, "limit"), Yaml.Text(map, "severity"));

    private static HookPolicy Hooks(YamlMappingNode map) =>
        new(int.TryParse(Yaml.Text(map, "finish_attempts"), out var attempts) ? attempts : HookPolicy.DefaultAttempts,
            Yaml.Text(map, "guidance") is { Length: > 0 } guidance ? guidance : HookPolicy.Full)
        {
            Ahead = Yaml.Text(map, "ahead") != "false",
        };

    private static TestSettings Tests(YamlMappingNode map) =>
        new(Yaml.Text(map, "missing_report"))
        {
            Redundancy = Yaml.Keys(map).Contains("redundancy") ? Yaml.Text(map, "redundancy") : "report",
            Regression = Yaml.Keys(map).Contains("regression") ? Yaml.Text(map, "regression") : "report",
            Uncovered = Yaml.Keys(map).Contains("uncovered") ? Yaml.Text(map, "uncovered") : "report",
            IsolatedFiles = Yaml.Texts(map, "isolated_files"),
            Commands = Table(Yaml.Map(map, "commands")),
            Setup = Table(Yaml.Map(map, "setup")),
        };

    private static IReadOnlyDictionary<string, string> Table(YamlMappingNode map) =>
        Yaml.Keys(map).ToDictionary(key => key, key => Yaml.Text(map, key));

    private static JudgeSettings Judge(YamlMappingNode map)
    {
        var votes = Yaml.Number(map, "votes") > 0 ? Yaml.Number(map, "votes") : DefaultVotes;
        return new JudgeSettings(votes, Yaml.Text(map, "model"), Yaml.Texts(map, "command"), Yaml.Text(map, "fail_history"));
    }

    private static IReadOnlyDictionary<string, string> Commands(YamlMappingNode packages) =>
        Yaml.Keys(packages).ToDictionary(language => language, language => Yaml.Text(Yaml.Map(packages, language), "command"));

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Extensions(YamlMappingNode packages) =>
        Yaml.Keys(packages).Where(language => Yaml.Keys(Yaml.Map(packages, language)).Contains("extensions"))
            .ToDictionary(language => language, language => Yaml.Texts(Yaml.Map(packages, language), "extensions"));

    /// <summary>The ignore file decides what the gate does not judge, so it is protected whether gate.yaml lists it or not.</summary>
    private const string IgnoreFile = ".c-leanignore";
}
