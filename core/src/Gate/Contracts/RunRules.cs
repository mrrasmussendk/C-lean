// When `c-lean run` may start, and what it tells the agent. The agent's own word never counts as evidence.
using Gate.Model;

namespace Gate.Contracts;

internal static class RunRules
{
    /// <summary>A shell answers 126 for a program it may not run and 127 for one that is not there.</summary>
    private static readonly IReadOnlyList<int> NotStarted = [126, 127];

    private const string Here = "./";

    private static readonly IReadOnlyList<string> TestDirectories = ["test", "spec"];

    /// <summary>The checks whose answer before the work makes their answer after it worthless.</summary>
    public static IReadOnlyList<string> Unproven(IReadOnlyList<AcceptanceCriterion> checks, IReadOnlyDictionary<string, int> before) =>
        checks.Select(check => (check, reason: Reason(check, before[check.Id]))).Where(judged => judged.reason.Length > 0)
            .Select(judged => $"{judged.check.Id}: {judged.reason}").ToList();

    private static string Reason(AcceptanceCriterion check, int exitCode) =>
        NotStarted.Contains(exitCode) ? $"`{check.Command}` cannot be started (exit {exitCode}), so its failure says nothing about the work. If the work has to create that program, call it from a script that exists."
        : check.PassesBefore && exitCode != 0 ? $"it is declared `before: pass` and already fails (exit {exitCode}). Repair that first."
        : !check.PassesBefore && exitCode == 0 ? "it already passes, so it cannot show that the work was done. Make it fail without the work, or declare `before: pass` in its verification if it guards something that must keep working."
        : "";

    /// <summary>
    /// The repository's files that a check consists of: those its command names, those in a test directory it names, and the change's own directory of checks.
    /// A test that the record allows the agent to modify is left out.
    /// </summary>
    public static IReadOnlyList<string> CheckFiles(ChangeRecord record, IReadOnlyList<string> tracked)
    {
        var named = record.Acceptance.Where(check => check.IsTest)
            .SelectMany(check => check.Command.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(word => word.Split("::")[0]).Select(word => word.StartsWith(Here) ? word[Here.Length..] : word).Select(word => word.TrimEnd('/')).ToHashSet();
        var directories = named.Where(name => TestDirectories.Any(name.Contains)).Select(name => name + "/").ToList();
        directories.Add(PlanRules.Checks(record.Id));
        return tracked.Where(path => named.Contains(path) || directories.Any(path.StartsWith))
            .Where(path => !Glob.MatchesAny(record.DeclaredTests, path)).ToList();
    }

    /// <summary>The first prompt of a session. It holds everything, because the agent may not be the one that began the work.</summary>
    public static string Brief(ChangeRecord record, string task, IReadOnlyList<string> checkFiles, IReadOnlyList<AcceptanceCriterion> holding) =>
        string.Join('\n', [
            $"Implement the change `{record.Id}` in this repository. Its change record is {record.Path}; it exists, so do not write another.",
            .. task.Length > 0 ? new[] { "", "The task:", "", task.Trim() } : [],
            "", "What the change must do:", "",
            .. record.Acceptance.Select(criterion => $"- {C1ChangeRecord.Describe(criterion)}"),
            .. OpenQuestions.In(record).Count > 0 ? new[] { "", $"Nobody has answered the points that start with `{OpenQuestions.Mark}`. Choose the reading that fits the task best, and name your choices when you stop." } : [],
            .. holding.Count > 0 ? new[] { "", "What earlier changes did, which works today and must keep working:", "" } : [],
            .. holding.Select(check => $"- {C1ChangeRecord.Describe(check)}"),
            "", "How this works:", "",
            "- When you stop, c-lean runs the commands above itself. Only their result counts. What still fails comes back to you.",
            "- Solve the task in general. Never write code that only recognises the checks.",
            $"- Do not change the checks or the policy of this repository. These files must stay as they are: {string.Join(", ", checkFiles)}, and every file c-lean protects.",
            "- If a check contradicts the task or cannot be met, also one of an earlier change, run `c-lean conflict \"<why>\"` and stop.",
            "- Some of the work may be there already. Look before you write.",
            "- Leave your changes uncommitted.",
        ]) + "\n";

    /// <summary>What did not hold, with the real output. It is the whole prompt of every turn after the first.</summary>
    public static string Report(IReadOnlyList<OpenItem> open) =>
        string.Join('\n', ["c-lean checked the work. This is still open:", .. open.SelectMany(item => new[] { "", $"## {item.Name}", "", item.Detail }), "", "Find the cause and fix it, then stop. The same checks run again."]) + "\n";
}
