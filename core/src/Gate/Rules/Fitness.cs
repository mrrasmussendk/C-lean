// The fitness functions a repository adds under .gate/fitness: each a number measured on the whole code, held to its limits.
using System.Globalization;
using Gate.Model;

namespace Gate.Rules;

internal static class Fitness
{
    public const string Directory = ".gate/fitness";

    public static IReadOnlyList<Finding> Check(CheckInput input) =>
        input.Fitness.Where(evidence => evidence.Function.Severity != Severities.Off).Select(Judged).ToList();

    /// <summary>
    /// One finding per function, always: at the function's severity when a limit is broken, and at report level
    /// with the measurement when all hold, so the number is on every check for whoever watches the trend.
    /// </summary>
    public static Finding Judged(FitnessEvidence evidence)
    {
        var function = evidence.Function;
        var broken = Broken(evidence).ToList();
        var measured = $"{function.Id}: measured {Shown(function, evidence.Head)}";
        var message = broken.Count > 0 ? $"{measured}, {string.Join(" and ", broken)}. {function.Fix}".TrimEnd() : $"{measured}, which holds (limit: {Limits(function)}).";
        return new Finding(function.Id, broken.Count > 0 ? function.Severity : Severities.Report, new Location($"{Directory}/{function.Id}.yaml", 0), message)
        {
            Fingerprint = $"{function.Id}|{Number(evidence.Head)}",
        };
    }

    /// <summary>The limits of a function in words, as the tables and the passing finding show them.</summary>
    public static string Limits(FitnessFunction function) =>
        string.Join(", ", new[]
        {
            function.Max is { } max ? $"max {Shown(function, max)}" : "",
            function.Min is { } min ? $"min {Shown(function, min)}" : "",
            function.Ratchet == FitnessFunction.Down ? "no higher than on the base" : function.Ratchet == FitnessFunction.Up ? "no lower than on the base" : "",
        }
        .Where(limit => limit.Length > 0));

    private static IEnumerable<string> Broken(FitnessEvidence evidence)
    {
        var function = evidence.Function;
        if (function.Max is { } max && evidence.Head > max)
        {
            yield return $"above the limit of {Shown(function, max)} (`max`)";
        }

        if (function.Min is { } min && evidence.Head < min)
        {
            yield return $"below the limit of {Shown(function, min)} (`min`)";
        }

        if (evidence.Base is { } before && Worse(function.Ratchet, evidence.Head, before))
        {
            yield return $"worse than the {Shown(function, before)} measured on the base of the change (`ratchet: {function.Ratchet}`: the number may only go {function.Ratchet} or stay)";
        }
    }

    private static bool Worse(string ratchet, double head, double before) =>
        ratchet == FitnessFunction.Down ? head > before : ratchet == FitnessFunction.Up && head < before;

    private static string Shown(FitnessFunction function, double value) =>
        function.Unit.Length > 0 ? $"{Number(value)} {function.Unit}" : Number(value);

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
