using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>What the native rules found in some files of the working tree. Not judged when none is in a language of the repository.</summary>
internal sealed record Examined(bool Judged, IReadOnlyList<Finding> Findings, double Seconds)
{
    public IReadOnlyList<string> Advice { get; init; } = [];

    public int ExitCode => Findings.Any(C6Hardening.Stops) ? C6Hardening.Blocked : C6Hardening.Passed;
}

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
        var path = Options.Value(arguments, Option, "");
        return Options.Has(arguments, Report.JsonOption) ? ForPrograms(root, path) : ForPeople(root, path);
    }

    private static int ForPrograms(string root, string path)
    {
        try
        {
            var examined = Check(root, path, Caller.FromEnvironment());
            Surroundings.Print(Report.Json(root, new Decision(examined.ExitCode, examined.Findings), Stats.PerFile, examined.Advice));
            return examined.ExitCode;
        }
        catch (GateFailure failure)
        {
            Surroundings.Print(Report.JsonFailure(failure.Message, Stats.PerFile));
            return C6Hardening.GateFailed;
        }
    }

    private static int ForPeople(string root, string path)
    {
        var examined = Check(root, path, Caller.FromEnvironment());

        foreach (var line in Lines(root, examined, Files.Relative(root, path)))
        {
            Surroundings.Print(line);
        }

        return examined.ExitCode;
    }

    /// <summary>The check of one file. It also counts how many edits each finding has survived.</summary>
    public static Examined Check(string root, string path, RunContext context)
    {
        var file = Files.Relative(root, path);
        return Counted(root, file, context, Examine(root, [file]));
    }

    /// <summary>The check that follows one edit. An agent in the middle of a change is not told what its next edit may settle; the finish check tells it.</summary>
    public static Examined AfterEdit(string root, string path, RunContext context)
    {
        var file = Files.Relative(root, path);
        var examined = Examine(root, [file]);
        return Counted(root, file, context, examined with { Findings = examined.Findings.Where(finding => !finding.Unfinished).ToList() });
    }

    private static Examined Counted(string root, string file, RunContext context, Examined examined)
    {
        if (!examined.Judged)
        {
            return examined;
        }

        var survived = Survived(root, file, examined.Findings);
        var attempt = context.Attempt > 0 ? context.Attempt : survived.Values.DefaultIfEmpty(1).Max();
        CheckLog.Write(root, new Measured(Stats.PerFile, examined.Seconds, examined.ExitCode) { Context = context with { Attempt = attempt } }, examined.Findings);
        return examined with { Advice = Attempts.Advice(survived, file) };
    }

    /// <summary>The findings in these files, with one analysis per language. A finding with a filed conflict no longer stops.</summary>
    public static Examined Examine(string root, IReadOnlyList<string> files)
    {
        var started = Surroundings.Seconds();
        var config = InputReader.Config(root);
        var byLanguage = ByLanguage(config, files);
        if (byLanguage.Count == 0)
        {
            return new Examined(false, [], 0);
        }

        var found = byLanguage.SelectMany(group => Analyzed(root, group.Language, group.Files)).ToList();
        return Weighed(root, config, found) with { Seconds = Surroundings.Seconds() - started };
    }

    /// <summary>The languages of the repository that some of these files are in, each with its files.</summary>
    public static IReadOnlyList<(string Language, IReadOnlyList<string> Files)> ByLanguage(Config config, IReadOnlyList<string> files) =>
        config.Languages
            .Select(language => (Language: language, Files: (IReadOnlyList<string>)files.Where(file => LanguageFiles.Extensions(config, language).Any(file.EndsWith)).ToList()))
            .Where(group => group.Files.Count > 0).ToList();

    /// <summary>The findings as gate.yaml, the baseline and the filed conflicts leave them.</summary>
    public static Examined Weighed(string root, Config config, IReadOnlyList<Finding> found)
    {
        var weighed = C6Hardening.Weighed(InputReader.Protected(root), Settings.Enforced(config, found));
        return new Examined(true, Conflicts.Weighed(HookFiles.Conflicts(root), weighed), 0);
    }

    public static IReadOnlyList<string> Lines(string root, Examined examined, string subject) =>
        examined.Judged ? [.. Report.Lines(root, examined.Findings), .. examined.Advice, $"c-lean: {subject}: {Report.Counts(examined.Findings)}"] : [];

    private static IReadOnlyList<Finding> Analyzed(string root, string language, IReadOnlyList<string> files)
    {
        NativeRunner.AnalyzeOnly(new Analysis(root, root, Path.Combine(root, Layout.EditOut)) { Edited = files }, [language]);
        return Documents.Read(Path.Combine(root, Layout.EditOut, language, "findings.sarif"), InterchangeText.Findings)
            .Where(finding => files.Contains(finding.Where.File)).ToList();
    }

    /// <summary>How many edits in a row each stopping finding of the file has survived.</summary>
    private static IReadOnlyDictionary<string, int> Survived(string root, string file, IReadOnlyList<Finding> findings)
    {
        var path = Path.Combine(root, Layout.Attempts);
        var state = Files.Read(path);
        var counts = Attempts.Next(state, findings.Where(C6Hardening.Stops).Select(finding => finding.Fingerprint).ToList());
        Files.Write(path, Attempts.State(state, file, counts));
        return counts;
    }
}
