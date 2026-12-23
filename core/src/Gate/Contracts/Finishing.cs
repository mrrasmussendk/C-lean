// How long the finish check holds an agent up: until nothing stops it, the attempts are used, or it stops making progress.
namespace Gate.Contracts;

/// <summary>Where one agent stands: the times in a row it tried to finish, and how often the same findings came back.</summary>
internal sealed record FinishState(int Attempt, int Repeats, string Findings);

internal static class Finishing
{
    /// <summary>The same findings this many times in a row after the first: the agent is not going to fix them.</summary>
    public const int RepeatLimit = 2;

    public static readonly FinishState Fresh = new(0, 0, "");

    private const int Fields = 3;

    public static FinishState Next(FinishState before, IReadOnlyList<string> fingerprints)
    {
        var findings = string.Join('\n', fingerprints.Distinct().Order(StringComparer.Ordinal));
        var same = before.Attempt > 0 && before.Findings == findings;
        return new FinishState(before.Attempt + 1, same ? before.Repeats + 1 : 0, findings);
    }

    public static bool Releases(FinishState state, int limit) =>
        state.Attempt > limit || state.Repeats >= RepeatLimit;

    public static string Text(FinishState state) => $"{state.Attempt}\n{state.Repeats}\n{state.Findings}";

    /// <summary>The state a file holds; a file that is missing or damaged is a fresh start.</summary>
    public static FinishState Read(string text)
    {
        var parts = text.Split('\n', Fields);
        return parts.Length == Fields && int.TryParse(parts[0], out var attempt) && int.TryParse(parts[1], out var repeats)
            ? new FinishState(attempt, repeats, parts[^1]) : Fresh;
    }
}
