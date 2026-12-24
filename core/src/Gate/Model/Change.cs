namespace Gate.Model;

internal sealed record Delta(IReadOnlyList<ComponentEdge> Add, IReadOnlyList<ComponentEdge> Remove);

internal sealed record Approval(string Approver, string At, string Digest);

/// <summary>Legacy sentences have an empty ID and always require human review.</summary>
internal sealed record AcceptanceCriterion(string Id, string Description, string Type, string Command)
{
    public bool IsTest => Type == "test";

    /// <summary>The check guards something that works already. Every other check has to fail before the work.</summary>
    public bool PassesBefore { get; init; }

    /// <summary>Written as given, when and then, which the description joins into one sentence.</summary>
    public bool IsScenario { get; init; }
}

/// <summary>A check of an earlier change, named `change/check`, that this change makes wrong on purpose.</summary>
internal sealed record ReplacedCheck(string Check, string Because);

/// <summary>One change.yaml (C1).</summary>
internal sealed record ChangeRecord(string Path, string Id, IReadOnlyList<string> Reasons, string Actor)
{
    public required Delta Delta { get; init; }

    public required IReadOnlyList<string> DeclaredTests { get; init; }

    /// <summary>The declared tests the change may delete; the rest of the declared tests it may only modify.</summary>
    public IReadOnlyList<string> DeletedTests { get; init; } = [];

    public IReadOnlyList<AcceptanceCriterion> Acceptance { get; init; } = [];

    /// <summary>What earlier changes promised and this one ends. Everything else they check has to keep working.</summary>
    public IReadOnlyList<ReplacedCheck> Replaces { get; init; } = [];

    public bool ExistsAtBase { get; init; }

    public bool Uncommitted { get; init; }

    public Approval? Approval { get; init; }
}

internal sealed record Commit(string Id, string Author, IReadOnlyList<string> Paths)
{
    /// <summary>The names and addresses of the commit's `Co-authored-by` trailers.</summary>
    public IReadOnlyList<string> CoAuthors { get; init; } = [];
}

internal sealed record LineRange(string Path, int Start, int End);

/// <summary>A Git rename candidate and the added lines in the comparison between its two blobs.</summary>
internal sealed record FileMove(string From, string To, IReadOnlyList<LineRange> Edits);

/// <summary>What the change did to the repository: its commits, oldest first, and the lines it touched.</summary>
internal sealed record ChangeSet(IReadOnlyList<Commit> Commits, IReadOnlyList<LineRange> Lines)
{
    /// <summary>Earlier changes in the trailing window, for the single-responsibility report.</summary>
    public IReadOnlyList<PastChange> History { get; init; } = [];
}

internal sealed record PastChange(string Reason, string Actor, IReadOnlyList<string> Paths);
