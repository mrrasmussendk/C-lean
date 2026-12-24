// The two ways `c-lean plan` can have the acceptance criteria written.
using Gate.Model;

namespace Gate.Contracts;

/// <summary>How criteria look, and what happens where the task can be read in two ways.</summary>
internal sealed record PlanStyle(string Coverage, string TwoReadings)
{
    /// <summary>The example criteria of the record, given the directory of the checks.</summary>
    public required Func<string, IReadOnlyList<string>> Form { get; init; }

    /// <summary>The criteria that this style does not accept.</summary>
    public Func<ChangeRecord, IReadOnlyList<string>> Unsettled { get; init; } = _ => [];

    /// <summary>What no command can decide stays a sentence for a person.</summary>
    public static readonly PlanStyle Sentences = new(
        "- One check per requirement, at most about fifteen.",
        "- Check only what the task says or clearly implies. Where it can be read in two ways, do not check your guess: add a plain sentence that starts with `Unclear:` and names both readings.")
    {
        Form = checks =>
        [
            "  - id: empty-input", "    description: An empty input file gives an empty report and exit code 0.",
            $"    verification: {{type: test, command: python3 {checks}empty_input.py}}",
            "  - id: old-reports", "    description: Reports without a date still work as before.",
            $"    verification: {{type: test, command: python3 {checks}old_reports.py, before: pass}}",
            "  - The report is easy to read.",
        ],
    };

    /// <summary>`--scenarios`: every criterion has given, when, then and a check, also a reading the agent had to choose.</summary>
    public static readonly PlanStyle Scenarios = new(
        "- One check per scenario, at most about thirty.",
        "- Check only what the task says or clearly implies. Where it can be read in two ways that a user would notice, choose the reading that fits its words and examples best, write that as a scenario with its own check, and name both readings in `assumes`. Every criterion is a scenario; plain sentences are refused.")
    {
        Form = checks =>
        [
            "  - id: empty-input", "    given: an input file without rows", "    when: the report is made", "    then: the report is empty and the exit code is 0",
            $"    verification: {{type: test, command: python3 {checks}empty_input.py}}",
            "  - id: old-reports", "    given: a report without a date", "    when: it is opened", "    then: it shows the same text as before",
            "    assumes: a missing date is allowed; the task could also mean that it is an error",
            $"    verification: {{type: test, command: python3 {checks}old_reports.py, before: pass}}",
        ],
        Unsettled = record => record.Acceptance.Where(criterion => !criterion.IsScenario || !criterion.IsTest)
            .Select(criterion => $"{Name(criterion)}: write it as a scenario with `given`, `when` and `then` and a verification of type test. If the task leaves it open, choose a reading and name it in `assumes`.")
            .ToList(),
    };

    private static string Name(AcceptanceCriterion criterion) => criterion.Id.Length > 0 ? criterion.Id : $"\"{criterion.Description}\"";
}
