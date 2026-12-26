// C4 Test admission: a change recorded as a fix brings a test that fails on the code before it.
using Gate.Model;

namespace Gate.Contracts;

/// <summary>
/// A test written after a fix passes, whatever it checks. Only the code before the fix can show that the test
/// detects the bug, so the head's tests also run against the production code of the base.
/// </summary>
internal static class RegressionTests
{
    public const string Rule = "C4.regression";
    private const string Fix = "fix";

    /// <summary>Whether the change needs the run: one record with the reason `fix`, and edits to test files.</summary>
    public static bool Wanted(Config config, IReadOnlyList<ChangeRecord> records, ChangeSet change) =>
        config.Tests.Regression != Severities.Off.Name && IsFix(records) && Edited(config, change).Count > 0;

    /// <summary>The test files, and whatever lies beside them such as test data, that the change touches.</summary>
    public static IReadOnlyList<string> Edited(Config config, ChangeSet change) =>
        change.Commits.SelectMany(commit => commit.Paths).Distinct()
            .Where(path => Glob.MatchesAny(config.TestPaths, path)).ToList();

    public static IEnumerable<Finding> Missing(CheckInput input)
    {
        var head = input.Revisions.Head;
        if (input.Config.Tests.Regression == Severities.Off.Name || !IsFix(input.Records))
        {
            return [];
        }

        if (Edited(input.Config, input.Change).Count == 0)
        {
            return [Finding(input, "the change is recorded as a fix and touches no test. Add a test that fails on the code before the fix, so that the bug cannot return unnoticed.")];
        }

        return !head.HasRegressionRun || Proof(input).Count > 0 ? []
            : [Finding(input, Unproven(head))];
    }

    /// <summary>The functions of the tests that show the bug of a fix. That is worth more than any sampled kill.</summary>
    public static IReadOnlySet<string> Proving(CheckInput input) =>
        (IsFix(input.Records) ? Proof(input) : []).Select(TestCases.Function).ToHashSet();

    /// <summary>Tests that pass now, fail on the code before the fix, and did not fail there already.</summary>
    private static IReadOnlyList<string> Proof(CheckInput input)
    {
        var failedAlready = Names(input.Revisions.Base.Tests, failed: true);
        var passes = Names(input.Revisions.Head.Tests, failed: false);
        return Names(input.Revisions.Head.Regression, failed: true)
            .Where(test => passes.Contains(test) && !failedAlready.Contains(test)).ToList();
    }

    /// <summary>Tests that could not even load say nothing about the behaviour, and the message must not claim they do.</summary>
    private static string Unproven(Snapshot head)
    {
        var known = head.Tests.Select(test => test.Name).ToHashSet();
        return head.Regression.Any(test => known.Contains(test.Name))
            ? "the change is recorded as a fix and none of its tests fails on the code before the fix. A test that passes with and without the fix does not show the bug: assert on what the bug made wrong."
            : "the change is recorded as a fix and its tests could not run on the code before the fix, for example because they import something the fix adds. Test the fix through an interface that existed before, or have the reviewer check that the test shows the bug.";
    }

    private static bool IsFix(IReadOnlyList<ChangeRecord> records) =>
        records.Count == 1 && records[0].Reasons.SequenceEqual([Fix]);

    private static IReadOnlySet<string> Names(IReadOnlyList<TestRun> tests, bool failed) =>
        tests.Where(test => test.Failed == failed).Select(test => test.Name).ToHashSet();

    private static Finding Finding(CheckInput input, string message) =>
        new(Rule, Severities.Named(input.Config.Tests.Regression), new Location(input.Records[0].Path, 0), $"{Rule}: {message}")
        {
            Fingerprint = $"{Rule}|{input.Records[0].Path}",
        };
}
