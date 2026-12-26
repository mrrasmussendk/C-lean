namespace Gate.Model;

/// <summary>`hooks` in gate.yaml: how long a finish check may hold an agent up, and how much an agent is told up front.</summary>
internal sealed record HookPolicy(int FinishAttempts, string Guidance)
{
    public const int DefaultAttempts = 5;

    /// <summary>Everything is in the agent's instruction file from the start.</summary>
    public const string Full = "full";

    /// <summary>The component, its edges and the change record arrive when the agent first opens a file they concern.</summary>
    public const string Scoped = "scoped";

    public static readonly HookPolicy Default = new(DefaultAttempts, Full);

    /// <summary>Whether the tests and mutants of each commit run in the background while the agent works on.</summary>
    public bool Ahead { get; init; } = true;

    public bool IsScoped => Guidance == Scoped;
}
