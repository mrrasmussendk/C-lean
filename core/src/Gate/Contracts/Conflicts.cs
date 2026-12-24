// A filed conflict excuses the finding it names while the agent works. It never lets the change merge: the full check still exits 3.
using Gate.Model;

namespace Gate.Contracts;

internal static class Conflicts
{
    public static IReadOnlyList<Finding> Weighed(IReadOnlyList<Conflict> filed, IReadOnlyList<Finding> findings) =>
        findings.Select(finding => filed.Any(conflict => conflict.Covers(finding)) ? Excused(finding) : finding)
            .OrderByDescending(finding => finding.Severity.Rank).ToList();

    private static Finding Excused(Finding finding) =>
        finding with { Severity = Severities.Report, Message = $"{finding.Message} (a conflict is filed; a human decides)" };
}
