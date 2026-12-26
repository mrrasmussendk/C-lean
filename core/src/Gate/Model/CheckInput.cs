namespace Gate.Model;

internal sealed record MutantPattern(string Path, string Mutator)
{
    /// <summary>`logging` or `guard`; empty matches a mutant in any context.</summary>
    public string Context { get; init; } = "";

    /// <summary>The source line without its indentation. Empty matches every line, so a waiver should have one.</summary>
    public string Code { get; init; } = "";

    /// <summary>What the mutant writes instead, for a line that holds several. Empty matches any.</summary>
    public string Replacement { get; init; } = "";
}

internal sealed record Verdict(string Hash, string Question, string Fingerprint, string Split);

/// <summary>The protected files a human controls: baseline, acknowledgements, ignore list, waivers, lockfile.</summary>
internal sealed record ProtectedData(IReadOnlySet<string> Baseline, IReadOnlySet<string> Acknowledged)
{
    public required IReadOnlyList<MutantPattern> MutationIgnore { get; init; }

    public required IReadOnlyList<MutantPattern> Waivers { get; init; }

    public required IReadOnlyList<Verdict> Lock { get; init; }
}

internal sealed record Revisions(Snapshot Base, Snapshot Head);

/// <summary>Everything `c-lean check` decides on. Built once by the collectors; every stage is a function of it.</summary>
internal sealed record CheckInput(Config Config, Architecture Architecture, ChangeSet Change, Revisions Revisions)
{
    public required IReadOnlyList<ChangeRecord> Records { get; init; }

    public required ProtectedData Protected { get; init; }

    public IReadOnlyList<string> ProjectPaths { get; init; } = [];

    /// <summary>The repository's own rules from .gate/rules, each with what it is judged on.</summary>
    public IReadOnlyList<RuleEvidence> Custom { get; init; } = [];

    /// <summary>The repository's own fitness functions from .gate/fitness, each with what it measured.</summary>
    public IReadOnlyList<FitnessEvidence> Fitness { get; init; } = [];

    public IReadOnlyList<FitnessFunction> Policies { get; init; } = [];

    public IReadOnlyList<Finding> Behavior { get; init; } = [];

    public IReadOnlyList<Finding> Acceptance { get; init; } = [];

    /// <summary>The rules that already block the change, for which its mutants were not run. Empty when they were.</summary>
    public IReadOnlyList<string> BlockedBefore { get; init; } = [];

    public ApiRevision Api { get; init; } = new([], []);
}
