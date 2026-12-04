namespace Gate.Model;

/// <summary>A bounded declarative contract: positional/named parameters and one scalar result.</summary>
internal sealed record ApiOperation(string Id, IReadOnlyList<ApiParameter> Parameters, ValueDomain Result);

internal sealed record ApiParameter(string Name, bool Required, ValueDomain Domain);

internal sealed record ValueDomain(string Type, bool Nullable, double? Min, double? Max, IReadOnlyList<string>? Values)
{
    /// <summary>Set containment within this scalar-domain model, not an implementation proof.</summary>
    public bool SubsetOf(ValueDomain other) =>
        Type == other.Type && (!Nullable || other.Nullable)
        && (other.Min is null || Min is { } min && min >= other.Min)
        && (other.Max is null || Max is { } max && max <= other.Max)
        && (other.Values is null || Values is not null && Values.All(other.Values.Contains));
}

internal sealed record ApiRevision(IReadOnlyList<ApiOperation> Base, IReadOnlyList<ApiOperation> Head);
