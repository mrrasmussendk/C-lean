namespace Gate.Model;

internal sealed record Explained(Finding Finding, string Fix);

/// <summary>The result of one check as another program reads it.</summary>
internal sealed record CheckResult(string Mode, int ExitCode, IReadOnlyList<Explained> Findings)
{
    public required string Version { get; init; }

    public IReadOnlyList<string> Advice { get; init; } = [];

    /// <summary>Why the gate itself failed, or empty.</summary>
    public string Error { get; init; } = "";
}
