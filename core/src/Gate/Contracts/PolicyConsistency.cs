using System.Globalization;
using Gate.Model;

namespace Gate.Contracts;

internal sealed record MetricBound(string Metric, double Value, string Source);

/// <summary>Exact interval intersection for finite scalar bounds; no claim about arbitrary custom-rule programs.</summary>
internal static class PolicyConsistency
{
    public static IReadOnlyList<Finding> Check(CheckInput input) =>
        [.. Definitions(input.Architecture, input.Policies, input.Fitness), .. MissingBases(input.Policies, input.Fitness)];

    public static IReadOnlyList<Finding> Definitions(Architecture architecture, IReadOnlyList<FitnessFunction> policies, IReadOnlyList<FitnessEvidence> evidence) =>
        [.. Intervals(policies, evidence), .. Components(architecture)];

    public static IReadOnlyList<Finding> Intervals(IReadOnlyList<FitnessFunction> policies, IReadOnlyList<FitnessEvidence> evidence)
    {
        var enforced = policies.Where(function => function.Severity.Rank > Severities.Report.Rank).ToList();
        var lower = enforced.Where(function => function.Min.HasValue).Select(function => Bound(function, function.Min!.Value, "min"))
            .Concat(Ratchets(enforced, evidence, FitnessFunction.Up)).ToList();
        var upper = enforced.Where(function => function.Max.HasValue).Select(function => Bound(function, function.Max!.Value, "max"))
            .Concat(Ratchets(enforced, evidence, FitnessFunction.Down)).ToList();
        return lower.Select(bound => bound.Metric).Intersect(upper.Select(bound => bound.Metric)).Order()
            .Select(metric => (Low: lower.Where(bound => bound.Metric == metric).MaxBy(bound => bound.Value)!, High: upper.Where(bound => bound.Metric == metric).MinBy(bound => bound.Value)!))
            .Where(pair => pair.Low.Value > pair.High.Value)
            .Select(pair => Blocking.At("POLICY.interval", new Location(".gate/fitness", 0), $"metric {pair.Low.Metric} has no permitted value: {pair.Low.Source} requires >= {Shown(pair.Low.Value)}, but {pair.High.Source} requires <= {Shown(pair.High.Value)}. Reconcile these two constraints."))
            .ToList();
    }

    private static MetricBound Bound(FitnessFunction function, double value, string source) =>
        new(function.Metric.Length > 0 ? function.Metric : function.Id, value, $"{function.Id}.{source}");

    private static IEnumerable<MetricBound> Ratchets(IReadOnlyList<FitnessFunction> enforced, IReadOnlyList<FitnessEvidence> evidence, string direction) =>
        evidence.Where(item => item.Base.HasValue && item.Function.Ratchet == direction && enforced.Any(function => function.Id == item.Function.Id))
            .Select(item => Bound(item.Function, item.Base!.Value, $"ratchet:{direction}"));

    public static IEnumerable<Finding> MissingBases(IReadOnlyList<FitnessFunction> policies, IReadOnlyList<FitnessEvidence> evidence) =>
        policies.Where(function => function.Severity.Rank > Severities.Report.Rank && function.Ratchet.Length > 0)
            .Where(function => !evidence.Any(item => item.Function.Id == function.Id && item.Base.HasValue))
            .Select(function => new Finding("POLICY.unknown", Severities.Report, new Location($".gate/fitness/{function.Id}.yaml", 0), $"{function.Id}: fixed bounds checked; ratchet consistency is unknown without a successful base measurement. Run a full check against the base."));

    private static IEnumerable<Finding> Components(Architecture architecture) =>
        architecture.Components.Where(component => component.Pure && component.Effect)
            .Select(component => Blocking.At("POLICY.component", new Location("architecture.yaml", 0), $"{component.Name} declares both pure: true and effect: true. Choose whether it permits effects."));

    private static string Shown(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
