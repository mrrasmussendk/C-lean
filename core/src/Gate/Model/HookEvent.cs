namespace Gate.Model;

/// <summary>What an agent's hook says about itself: the event, where the agent works and which file it is about to touch or has touched.</summary>
internal sealed record HookEvent(string Name, string Directory, string File)
{
    public string Session { get; init; } = "";

    /// <summary>The subagent the event comes from, or empty. A subagent has a context of its own.</summary>
    public string Subagent { get; init; } = "";

    public string Agent { get; init; } = "";

    public string Model { get; init; } = "";

    public string Tool { get; init; } = "";

    /// <summary>Whether the agent only goes on because a finish hook held it up before.</summary>
    public bool HeldUp { get; init; }
}
