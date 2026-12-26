namespace Gate.Model;

internal sealed record Node(string Id, string Kind, string Component, string File)
{
    public bool Test { get; init; }

    public bool Effect { get; init; }

    /// <summary>True only when all calls and direct effects of this function are resolved.</summary>
    public bool EffectsComplete { get; init; }

    public bool Property { get; init; }

    public int Line { get; init; }
}

internal sealed record Edge(string From, string To, string Kind);

internal sealed record Graph(IReadOnlyList<Node> Nodes, IReadOnlyList<Edge> Edges)
{
    /// <summary>Adapter assertion covering dispatch, callbacks, external calls and test entry points.</summary>
    public bool CallsComplete { get; init; }
}

internal sealed record Sequence(string Hash, int StartLine, int EndLine);

internal sealed record Unit(string Id, string File, string Hash, IReadOnlyList<Sequence> Sequences)
{
    public int StartLine { get; init; }

    public int EndLine { get; init; }

    public bool Test { get; init; }

    public int Callers { get; init; }
}

internal sealed record Mutant(string File, int Line, string Mutator, string Status)
{
    public required IReadOnlyList<string> KilledBy { get; init; }

    public string Context { get; init; } = "";

    public string Replacement { get; init; } = "";

    public string Id { get; init; } = "";

    /// <summary>The source line without its indentation; empty when the report has no source.</summary>
    public string Code { get; init; } = "";
}

internal sealed record TestRun(string Name, double Seconds)
{
    public bool Failed { get; init; }

    public string File { get; init; } = "";
}

internal sealed record SwitchHit(string Id, string Root, string File)
{
    /// <summary>False when the mutant would not have changed the value of its expression. True when the adapter does not say.</summary>
    public bool Differs { get; init; } = true;
}

/// <summary>One mutant a native package proposes: replace bytes [Start, End) of the file with the replacement.</summary>
internal sealed record MutantPlan(string Id, string File, string Mutator, string Replacement)
{
    public int Line { get; init; }

    public int Column { get; init; }

    public int Start { get; init; }

    public int End { get; init; }

    public string Context { get; init; } = "";

    /// <summary>Set by the package when it already knows the outcome, as for a mutant that does not compile.</summary>
    public string Status { get; init; } = "";
}

/// <summary>mutants.json: the mutants, and whether the package compiled them into the checkout behind a switch.</summary>
internal sealed record MutantSheet(bool Switched, IReadOnlyList<MutantPlan> Plans);

internal sealed record MutantResult(MutantPlan Plan, string Status, IReadOnlyList<string> KilledBy);

internal sealed record Span(string Id, string Parent, string Component);

/// <summary>Spans sharing an OTLP trace ID in one language's report. Span IDs are local to this trace.</summary>
internal sealed record Trace(IReadOnlyList<Span> Spans);

/// <summary>Everything the native packages wrote for one revision, all languages merged.</summary>
internal sealed record Snapshot(IReadOnlyList<Finding> Findings, Graph Graph, IReadOnlyList<Unit> Units)
{
    public required bool HasMutationReport { get; init; }

    public required IReadOnlyList<Mutant> Mutants { get; init; }

    public required IReadOnlyList<TestRun> Tests { get; init; }

    /// <summary>Whether the head's tests also ran on the production code of the base.</summary>
    public bool HasRegressionRun { get; init; }

    public IReadOnlyList<TestRun> Regression { get; init; } = [];

    public required IReadOnlyList<Trace> Traces { get; init; }
}
