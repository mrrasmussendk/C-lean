using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>What the check of one file found, ready to show.</summary>
internal sealed record FileResult(int ExitCode, IReadOnlyList<string> Lines);

/// <summary>
/// `c-lean check --file &lt;path&gt;`: the rules of one language on the working tree, reported for one file.
/// It is the inner loop: seconds after an edit, not minutes before a merge. CI remains the gate.
/// </summary>
internal static class FileCheck
{
    public const string Option = "--file";

    public static int Run(IReadOnlyList<string> arguments)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var result = Check(root, Options.Value(arguments, Option, ""));
        foreach (var line in result.Lines)
        {
            Surroundings.Print(line);
        }

        return result.ExitCode;
    }

    /// <summary>The check that follows one edit. It also counts how many edits each finding has survived.</summary>
    public static FileResult Check(string root, string path)
    {
        var file = Files.Relative(root, path);
        var findings = Findings(root, [file]);
        return findings.Judged ? Result(root, findings.Found, Advice(root, file, findings.Found), file) : new FileResult(C6Hardening.Passed, []);
    }

    /// <summary>The check when an agent finishes: every file the change touched, with one analysis per language.</summary>
    public static FileResult CheckAll(string root, IReadOnlyList<string> files)
    {
        var findings = Findings(root, files);
        return findings.Judged ? Result(root, findings.Found, [], $"{files.Count} changed files") : new FileResult(C6Hardening.Passed, []);
    }

    private static FileResult Result(string root, IReadOnlyList<Finding> findings, IReadOnlyList<string> advice, string subject) =>
        new(ExitCode(findings), [.. Report.Lines(root, findings), .. advice, $"c-lean: {subject}: {Report.Counts(findings)}"]);

    private static int ExitCode(IReadOnlyList<Finding> findings) =>
        findings.Any(C6Hardening.Stops) ? C6Hardening.Blocked : C6Hardening.Passed;

    /// <summary>What the packages find in these files. Not judged when none is in a language of the repository.</summary>
    private static (bool Judged, IReadOnlyList<Finding> Found) Findings(string root, IReadOnlyList<string> files)
    {
        var started = Surroundings.Seconds();
        var config = InputReader.Config(root);
        var byLanguage = config.Languages
            .Select(language => (language, files: files.Where(file => LanguageFiles.Extensions(config, language).Any(file.EndsWith)).ToList()))
            .Where(group => group.files.Count > 0).ToList();
        if (byLanguage.Count == 0)
        {
            return (false, []);
        }

        var found = byLanguage.SelectMany(group => Analyzed(root, group.language, group.files)).ToList();
        var findings = C6Hardening.Weighed(InputReader.Protected(root), Settings.Enforced(config, found));
        CheckLog.Write(root, new Measured(Stats.PerFile, Surroundings.Seconds() - started, ExitCode(findings)), findings);
        return (true, findings);
    }

    private static IReadOnlyList<Finding> Analyzed(string root, string language, IReadOnlyList<string> files)
    {
        NativeRunner.AnalyzeEdit(root, language, files);
        return Documents.Read(Path.Combine(root, Layout.EditOut, language, "findings.sarif"), InterchangeText.Findings)
            .Where(finding => files.Contains(finding.Where.File)).ToList();
    }

    /// <summary>Counts how many edits each stopping finding has survived, and says when it is time to file a conflict.</summary>
    private static IReadOnlyList<string> Advice(string root, string file, IReadOnlyList<Finding> findings)
    {
        var path = Path.Combine(root, Layout.Attempts);
        var state = Files.Read(path);
        var counts = Attempts.Next(state, findings.Where(C6Hardening.Stops).Select(finding => finding.Fingerprint).ToList());
        Files.Write(path, Attempts.State(state, file, counts));
        return Attempts.Advice(counts);
    }
}
