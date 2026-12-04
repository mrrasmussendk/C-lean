using System.Globalization;
using System.Text.RegularExpressions;
using Gate.Model;
using YamlDotNet.RepresentationModel;

namespace Gate.Parse;

/// <summary>Reads one fitness function of .gate/fitness, and says what is wrong with one that cannot be used.</summary>
internal static class FitnessText
{
    private static readonly IReadOnlyList<string> Ratchets = ["", FitnessFunction.Down, FitnessFunction.Up];
    private static readonly IReadOnlyList<string> Numbers = ["max", "min", "timeout_seconds"];

    public static FitnessFunction Function(string text)
    {
        var root = Yaml.Root(text);
        return new FitnessFunction(Yaml.Text(root, "id"), Yaml.Text(root, "definition"), Severities.Named(Yaml.Text(root, "severity")), Yaml.Text(root, "command"))
        {
            Metric = Yaml.Text(root, "metric"),
            Max = Number(root, "max"),
            Min = Number(root, "min"),
            Ratchet = Yaml.Text(root, "ratchet"),
            Unit = Yaml.Text(root, "unit"),
            Files = Yaml.Texts(root, "files"),
            Fix = Yaml.Text(root, "fix"),
            TimeoutSeconds = Number(root, "timeout_seconds") ?? FitnessFunction.DefaultTimeoutSeconds,
        };
    }

    /// <summary>The measurement a command printed: the number on the last line that is not blank. Null when that is no number.</summary>
    public static double? Measurement(string output) => Parsed(LastLine(output));

    public static string LastLine(string output) =>
        output.Split('\n').Select(line => line.Trim()).LastOrDefault(line => line.Length > 0, "");

    /// <summary>What is wrong with a file that parses, each as `line: reason`. The file is named after the function.</summary>
    public static IReadOnlyList<string> Problems(string name, string text)
    {
        var root = Yaml.Root(text);
        var function = Function(text);
        IReadOnlyList<string> problems =
        [
            function.Id != name ? $"`id` is '{function.Id}' but the file is named {name}.yaml. Give both the same ID." : "",
            !Regex.IsMatch(name, RuleText.IdForm) ? $"the ID '{name}' must be capital letters, digits and hyphens, starting with a letter, as in BUNDLE-SIZE." : "",
            RuleTable.Entries.Any(entry => entry.Id == name) ? $"'{name}' is a rule of the gate itself. Choose another ID." : "",
            function.Definition.Length == 0 ? "`definition` is missing. Say in one sentence what must hold." : "",
            !RuleText.Severities.Contains(Yaml.Text(root, "severity")) ? "`severity` must be block, warn, report or off." : "",
            Yaml.Keys(root).Contains("metric") && string.IsNullOrWhiteSpace(function.Metric) ? "`metric` must be a nonempty scalar identity for one measurement and scale." : "",
            function.TimeoutSeconds <= 0 ? "`timeout_seconds` must be positive." : "",
            function.Command.Length == 0 ? "`command` is missing. Name the program that prints the measurement, a number, as the last line of its output." : "",
            !Ratchets.Contains(function.Ratchet) ? $"`ratchet` is '{function.Ratchet}', and must be down (the number may not rise above the base's) or up (it may not fall below it)." : "",
            function.Max is null && function.Min is null && function.Ratchet.Length == 0 ? "there is no limit. Give at least one of `max`, `min` and `ratchet`." : "",
            function.Max < function.Min ? $"`max` is {Yaml.Text(root, "max")} and `min` is {Yaml.Text(root, "min")}: no number is within both." : "",
            .. Numbers.Where(key => Yaml.Keys(root).Contains(key) && Number(root, key) is null).Select(key => $"`{key}` must be a finite number."),
        ];
        return problems.Where(problem => problem.Length > 0).Select(problem => $"1: {problem}").ToList();
    }

    private static double? Number(YamlMappingNode map, string key) => Parsed(Yaml.Text(map, key));

    private static double? Parsed(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : null;
}
