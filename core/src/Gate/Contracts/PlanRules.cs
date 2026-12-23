// What `c-lean plan` asks of the agent that writes the checks, and what a proposal needs before its checks are tried.
using Gate.Model;

namespace Gate.Contracts;

internal static class PlanRules
{
    /// <summary>The directory of the checks that belong to one change. An agent that does the work may not touch it.</summary>
    public static string Checks(string id) => $"checks/{id}/";

    public static bool Allowed(string id, string path) =>
        path == $"{C1ChangeRecord.Directory}{id}.yaml" || path.StartsWith(Checks(id));

    public static IReadOnlyList<string> Problems(string id, ChangeRecord record, PlanStyle style)
    {
        var checks = record.Acceptance.Where(check => check.IsTest).ToList();
        return
        [
            .. C1ChangeRecord.Lacks(record),
            .. record.Id == id ? [] : new[] { $"`id` is '{record.Id}' and must be '{id}'." },
            .. checks.Count > 0 ? [] : new[] { "No acceptance criterion has a verification of type test. Write at least one check." },
            .. checks.Where(check => !check.Command.Contains(Checks(id))).Select(check => $"{check.Id}: the command must run a file in {Checks(id)}, so that it cannot be changed later."),
            .. style.Unsettled(record),
        ];
    }

    public static string Brief(string id, string task, PlanStyle style) =>
        string.Join('\n', [
            "Write the acceptance checks for the task below. Do not do the task: another agent does it later, and your checks decide whether it succeeded.",
            "", "The task:", "", task.Trim(), "",
            "What to write:", "",
            $"1. Checks in {Checks(id)}: small programs that run from the root of the repository, use the result the way its user would, and exit 0 only when the requirement holds. On failure they print what they expected and what they got.",
            $"2. The change record {C1ChangeRecord.Directory}{id}.yaml, in this form:", "",
            $"id: {id}", "reason: feature   # or fix, refactor, dependency, performance, compliance", "actor: the person who asked", "acceptance:",
            .. style.Form(Checks(id)), "",
            "How to choose the checks:", "",
            "- Go through the task sentence by sentence. Cover every requirement a program can observe, with the exact names, formats, exit codes and examples the task gives, and the edge cases that follow from it.",
            style.TwoReadings,
            "- Do not depend on names or files inside the solution that the task does not mention.",
            $"{style.Coverage} Each finishes within a minute, needs no network, cleans up after itself, and does not depend on another check.",
            "- c-lean runs every check now, before the work. Each must fail, and because the requirement does not hold yet. Only a check of something that works today and must keep working passes now; mark it `before: pass`.",
            "- A command is one program with arguments separated by spaces. No shell reads it.",
            "- Leave everything uncommitted, and change no other file.",
        ]) + "\n";
}
