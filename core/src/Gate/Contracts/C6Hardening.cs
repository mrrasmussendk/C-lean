// C6 Hardening: decides the exit code from the findings, the baseline, the acknowledgements and a filed conflict.
using Gate.Model;

namespace Gate.Contracts;

internal sealed record Decision(int ExitCode, IReadOnlyList<Finding> Findings);

internal static class C6Hardening
{
    public const int Passed = 0;
    public const int Blocked = 1;
    public const int GateFailed = 2;
    public const int ConflictFiled = 3;
    public const string ConflictDirectory = "conflicts/";

    public static Decision Decide(ProtectedData data, ChangeSet change, IReadOnlyList<Finding> findings)
    {
        var weighed = Weighed(data, findings);
        if (change.Commits.Any(commit => commit.Paths.Any(path => path.StartsWith(ConflictDirectory))))
        {
            return new Decision(ConflictFiled, weighed);
        }

        var stops = weighed.Any(Stops);
        return new Decision(stops ? Blocked : Passed, weighed);
    }

    /// <summary>The findings as the baseline and the acknowledgements leave them, heaviest first.</summary>
    public static IReadOnlyList<Finding> Weighed(ProtectedData data, IReadOnlyList<Finding> findings) =>
        findings.Select(finding => Weigh(data, finding)).OrderByDescending(finding => finding.Severity.Rank).ToList();

    public static bool Stops(Finding finding) => finding.Severity.Rank >= Severities.Warn.Rank;

    /// <summary>
    /// A baselined finding is reported, not enforced. An acknowledged warning no longer stops the merge.
    /// A finding without a fingerprint cannot be either: an empty entry in a list must not excuse it.
    /// </summary>
    private static Finding Weigh(ProtectedData data, Finding finding)
    {
        var named = finding.Fingerprint.Length > 0;
        var baselined = named && data.Baseline.Contains(finding.Fingerprint);
        var acknowledged = named && finding.Severity == Severities.Warn && data.Acknowledged.Contains(finding.Fingerprint);
        return baselined || acknowledged ? finding with { Severity = Severities.Report } : finding;
    }
}
