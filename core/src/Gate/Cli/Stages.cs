using Gate.Contracts;
using Gate.Model;
using Gate.Rules;

namespace Gate.Cli;

internal sealed record Stage(string Name, Func<CheckInput, IReadOnlyList<Finding>> Check);

/// <summary>The stages of `c-lean check`, in the order they run. Each is a function of the input.</summary>
internal static class Stages
{
    public const string All = "all";

    public static readonly IReadOnlyList<Stage> Named =
    [
        new("policy", PolicyConsistency.Check),
        new("compatibility", ApiCompatibility.Check),
        new("contracts", input => input.Behavior),
        new("effects", EffectAnalysis.Check),
        new("boundaries", InformationHiding.Check),
        new("structure", input => ProjectStructure.Check(input.Architecture.Structure, input.ProjectPaths)),
        new("rules", Rules),
        new("fitness", FitnessStage),
        new("delta", C2ArchitectureDelta.Check),
        new("tests", C4TestAdmission.Check),
        new("trace", C3TraceCheck.Check),
        new("judge", C5VerdictLockfile.Check),
    ];

    public static IReadOnlyList<Finding> Run(CheckInput input, string stage) =>
        Named.Where(named => stage == All || named.Name == stage)
            .SelectMany(named => named.Check(input))
            .Distinct()
            .ToList();

    /// <summary>The stages that read sources and history only, so their findings are final before any test runs.</summary>
    private static readonly IReadOnlyList<string> Static = ["policy", "effects", "boundaries", "structure", "rules", "delta"];

    public static IReadOnlyList<Finding> BeforeTests(CheckInput input) =>
        Static.SelectMany(stage => Run(input, stage)).Distinct().ToList();

    private static IReadOnlyList<Finding> FitnessStage(CheckInput input) =>
        [.. PolicyConsistency.Intervals(input.Fitness.Select(item => item.Function).ToList(), input.Fitness), .. Fitness.Check(input)];

    private static IReadOnlyList<Finding> Rules(CheckInput input) =>
    [
        .. input.Revisions.Head.Findings,
        .. C1ChangeRecord.Check(input),
        .. input.Acceptance,
        .. HD02.Check(input),
        .. HD03.Check(input),
        .. DU01.Check(input),
        .. TS03.Check(input),
        .. FR01.Check(input),
        .. FR03.Check(input),
        .. FR04.Check(input),
        .. Responsibility.Check(input),
        .. Custom.Check(input),
    ];
}
