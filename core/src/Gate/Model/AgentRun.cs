namespace Gate.Model;

/// <summary>What `c-lean run` asks of a coding agent in one turn. An empty session starts a new one.</summary>
internal sealed record AgentTurn(string Prompt, string Session)
{
    /// <summary>Empty leaves the choice to the agent's own settings.</summary>
    public string Model { get; init; } = "";

    /// <summary>Let the agent run any command without asking. Otherwise it may edit files here and its own settings decide the rest.</summary>
    public bool FullAccess { get; init; }

    public int Minutes { get; init; }

    /// <summary>What is left to spend in dollars; null is no limit.</summary>
    public double? Budget { get; init; }
}

/// <summary>How a turn ended, in the agent's words. None of it decides whether the work is done.</summary>
internal sealed record AgentReply(string Session, string Message, string Failure)
{
    /// <summary>In dollars; null when the agent does not say.</summary>
    public double? Cost { get; init; }
}

/// <summary>Something that keeps a run from being done: a check that fails, a rule, or a file the agent had to leave alone.</summary>
internal sealed record OpenItem(string Name, string Detail);

/// <summary>What earlier changes left behind: their records, the checks that still count, and the files of all their checks.</summary>
internal sealed record EarlierWork(IReadOnlyList<ChangeRecord> Records, IReadOnlyList<AcceptanceCriterion> Checks, IReadOnlyList<string> Files);

internal sealed record RunRound(string Agent, string Session, double? Cost, IReadOnlyList<string> Open);

/// <summary>
/// A run as its file holds it: which record it is about, the content of the files that must not change, and what each
/// check answered before the work. It outlives the agent's session, so another agent can go on with the work.
/// </summary>
internal sealed record RunState(string Digest, IReadOnlyDictionary<string, string> Fixed, IReadOnlyDictionary<string, int> Before)
{
    public IReadOnlyList<RunRound> Rounds { get; init; } = [];

    public string Outcome { get; init; } = "";
}
