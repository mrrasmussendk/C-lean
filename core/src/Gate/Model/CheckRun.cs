namespace Gate.Model;

/// <summary>Who ran a check, so that runs of different agents and models can be compared.</summary>
internal sealed record RunContext(string Session, string Agent, string Model)
{
    /// <summary>Which try this is: the edits a finding has survived, the times in a row the agent tried to finish, or what a runner says.</summary>
    public int Attempt { get; init; }

    public string Version { get; init; } = "";
}

/// <summary>One line of the gate's own log: what one check cost and what it found.</summary>
internal sealed record CheckRun(string At, string Mode, string Change, double Seconds)
{
    public required int ExitCode { get; init; }

    /// <summary>Findings that stop a merge (block or warn), counted per rule.</summary>
    public required IReadOnlyDictionary<string, int> Findings { get; init; }

    public RunContext Context { get; init; } = new("", "", "");

    /// <summary>Whether the finish check let the agent go with findings left.</summary>
    public bool Released { get; init; }
}
