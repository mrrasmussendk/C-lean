// What the task leaves open. A person answers it before the work, because an agent that guesses looks the same as one that knows.
using Gate.Model;

namespace Gate.Contracts;

internal static class OpenQuestions
{
    /// <summary>How a criterion starts that names two readings of the task, or an example that contradicts its rules.</summary>
    public const string Mark = "Unclear:";

    public static IReadOnlyList<string> In(ChangeRecord record) =>
        record.Acceptance.Where(criterion => !criterion.IsTest).Select(criterion => criterion.Description.Trim())
            .Where(sentence => sentence.StartsWith(Mark, StringComparison.OrdinalIgnoreCase)).ToList();
}
