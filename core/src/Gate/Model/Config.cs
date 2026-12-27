namespace Gate.Model;

internal sealed record RuleSetting(int Limit, string Severity);

internal sealed record TestSettings(string MissingReport)
{
    public string Redundancy { get; init; } = "report";

    /// <summary>What a fix without a test that fails on the code before it is: report, warn, block or off.</summary>
    public string Regression { get; init; } = "report";

    /// <summary>What a changed line is that no test reaches: block, warn, report or off. `c-lean init` writes block, so that an update stops nobody.</summary>
    public string Uncovered { get; init; } = "report";

    /// <summary>Whether a new test without a kill of its own can stop a change. Otherwise a check does not look for every killer.</summary>
    public bool AdmitsOnUniqueKill => Redundancy == Severities.Block.Name || Redundancy == Severities.Warn.Name;

    /// <summary>Languages whose test files run independently in deterministic, isolated processes.</summary>
    public IReadOnlyList<string> IsolatedFiles { get; init; } = [];

    /// <summary>Per language: the project's own command that runs its tests and writes JUnit XML to $GATE_JUNIT.</summary>
    public required IReadOnlyDictionary<string, string> Commands { get; init; }

    /// <summary>Per language: a command run once in a fresh checkout before any test run (restore, install).</summary>
    public required IReadOnlyDictionary<string, string> Setup { get; init; }
}

internal sealed record JudgeSettings(int Votes, string Model, IReadOnlyList<string> Command, string FailHistory);

internal sealed record Config(
    string Spec,
    IReadOnlyList<string> Languages,
    IReadOnlyList<string> Implementers,
    IReadOnlyDictionary<string, RuleSetting> Rules,
    IReadOnlyList<string> Protected)
{
    public bool RequireHumanApproval { get; init; }

    public required TestSettings Tests { get; init; }

    public required JudgeSettings Judge { get; init; }

    public HookPolicy Hooks { get; init; } = HookPolicy.Default;

    public ReviewPolicy? Approvals { get; init; }

    public required IReadOnlyDictionary<string, string> Commands { get; init; }

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Extensions { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>Whether a commit was written by an implementer identity, which may propose but never approve or configure.</summary>
    public bool Implements(Commit commit) => Implementer(commit).Length > 0;

    /// <summary>The author or co-author of the commit who is an implementer, or empty. An agent often commits under a developer's name.</summary>
    public string Implementer(Commit commit) =>
        commit.CoAuthors.Prepend(commit.Author).FirstOrDefault(person => Implementers.Any(person.Contains), "");

    /// <summary>`paths.tests`: the globs of test code.</summary>
    public IReadOnlyList<string> TestPaths { get; init; } = [];

    /// <summary>`paths.excluded`: folders and files the gate leaves alone.</summary>
    public IReadOnlyList<string> Excluded { get; init; } = [];
}

internal sealed record Component(string Name, IReadOnlyList<string> Paths, bool Effect, bool Boundary)
{
    public bool CoreLogic { get; init; }

    public bool Pure { get; init; }

    /// <summary>Null leaves visibility unrestricted; an empty list exports nothing.</summary>
    public IReadOnlyList<string>? Exports { get; init; }
}

internal sealed record ComponentEdge(string From, string To);

internal sealed record StructureRule(string Path, IReadOnlyList<string> Required, IReadOnlyList<string> Allowed, Severity Severity)
{
    public bool AdditionalFiles { get; init; }
}

internal sealed record Architecture(IReadOnlyList<Component> Components, IReadOnlyList<ComponentEdge> Edges)
{
    public IReadOnlyList<StructureRule> Structure { get; init; } = [];
}
