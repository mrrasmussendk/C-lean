using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Collect;

/// <summary>Execute only the commands of one valid change record. Human criteria stay in C1.</summary>
internal static class AcceptanceFiles
{
    private const int TimeoutSeconds = 120;
    private const int OutputLimit = 1000;

    public static IReadOnlyList<Finding> Evidence(string root, CheckInput input)
    {
        if (input.Records.Count != 1 || !input.Records[0].Acceptance.Any(item => item.IsTest))
        {
            return [];
        }

        var record = input.Records[0];
        var valid = !C1ChangeRecord.Check(input).Any(C6Hardening.Stops);
        var location = new Location(record.Path, 0);
        return record.Acceptance.Where(item => item.IsTest)
            .Select(item => valid ? Verify(root, location, item)
                : new Finding("C1.acceptance", Severities.Block, location, $"{item.Id} was not run. Resolve the change record findings first."))
            .ToList();
    }

    /// <summary>Run the command of one criterion in the repository root.</summary>
    public static ProcessResult Execute(string root, AcceptanceCriterion item) =>
        Processes.Run(OwnCommand.Call(root, item.Command) with { TimeoutSeconds = TimeoutSeconds });

    private static Finding Verify(string root, Location location, AcceptanceCriterion item)
    {
        var result = Execute(root, item);
        var description = C1ChangeRecord.Describe(item);
        if (result.ExitCode == 0)
        {
            return new Finding("C1.acceptance", Severities.Report, location, $"{description} passed (exit 0).");
        }

        var output = $"{result.Error}\n{result.Output}".Trim();
        var detail = output.Length > OutputLimit ? output[..OutputLimit] + "…" : output;
        return new Finding("C1.acceptance", Severities.Block, location, $"{description} failed (exit {result.ExitCode}). {detail}".TrimEnd());
    }
}
