using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>How a finding is shown: severity, rule and place on one line, then what is wrong and the offending source line.</summary>
internal static class Report
{
    public const string JsonOption = "--json";

    /// <summary>The same decision for a program: every finding with its fix guidance, on one line of JSON.</summary>
    public static string Json(string root, Decision decision, string mode, IReadOnlyList<string> advice)
    {
        var extensions = InputReader.Extensions(root);
        return CheckResultText.Line(new CheckResult(mode, decision.ExitCode, decision.Findings.Select(finding => new Explained(finding, Fix(extensions, finding.Rule))).ToList())
        {
            Version = DoctorCommand.CoreVersion,
            Advice = advice,
        });
    }

    public static string JsonFailure(string message, string mode) =>
        CheckResultText.Line(new CheckResult(mode, C6Hardening.GateFailed, []) { Version = DoctorCommand.CoreVersion, Error = message });

    /// <summary>What `c-lean explain` says about fixing a rule. A contract's finding says it in its message.</summary>
    private static string Fix(Extensions extensions, string rule) =>
        RuleTable.Entries.Where(entry => entry.Id == rule).Select(entry => entry.Guidance)
            .Concat(extensions.Rules.Where(own => own.Id == rule).Select(own => own.Fix))
            .Concat(extensions.Fitness.Where(function => function.Id == rule).Select(function => function.Fix))
            .FirstOrDefault("");

    public static IReadOnlyList<string> Lines(string root, IReadOnlyList<Finding> findings) =>
        findings.SelectMany(finding => Lines(root, finding)).ToList();

    public static string Counts(IReadOnlyList<Finding> findings) =>
        string.Join(", ", new[] { Severities.Block, Severities.Warn, Severities.Report }
            .Select(severity => $"{findings.Count(finding => finding.Severity == severity)} {severity.Name}"));

    private static IEnumerable<string> Lines(string root, Finding finding)
    {
        var where = finding.Where;
        var place = where.Line > 0 ? $"{where.File}:{where.Line}" : where.File;
        var source = where.Line > 0 ? Files.Read(Path.Combine(root, where.File)).Split('\n') : [];
        var text = where.Line > 0 && where.Line <= source.Length ? source[where.Line - 1].TrimEnd() : "";
        return text.Length > 0
            ? [$"{finding.Severity.Name} {finding.Rule} {place}", $"    {finding.Message}", $"    {where.Line} | {text}", ""]
            : [$"{finding.Severity.Name} {finding.Rule} {place}", $"    {finding.Message}", ""];
    }
}
