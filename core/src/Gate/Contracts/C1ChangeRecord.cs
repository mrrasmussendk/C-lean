// C1 Change record: every change carries one change record with exactly one reason.
using System.Security.Cryptography;
using System.Text;
using Gate.Model;

namespace Gate.Contracts;

internal static class C1ChangeRecord
{
    public const string Directory = "changes/";

    private static readonly IReadOnlyList<string> Taxonomy = ["feature", "fix", "refactor", "dependency", "performance", "compliance"];

    public static IReadOnlyList<Finding> Check(CheckInput input)
    {
        var records = input.Records;
        if (records.Count != 1)
        {
            return [Blocking.At("C1.record", new Location(Directory, 0), $"the change touches {records.Count} change records under {Directory} ({string.Join(", ", records.Select(record => record.Path).DefaultIfEmpty("none"))}), required exactly 1. A change that has none needs `c-lean change new <id>` committed before implementation; a change that needs two is two changes.")];
        }

        var record = records[0];
        var problems = Problems(record);
        if (input.Config.RequireHumanApproval)
        {
            problems = problems.Concat(ApprovalProblems(input.Config, record)).Concat(CommitProblems(input, record));
        }

        return [.. problems.Select(problem => Blocking.At(problem.Rule, new Location(record.Path, 0), problem.Message)),
            .. record.Acceptance.Where(criterion => !criterion.IsTest).Select(criterion => Criterion(record, Describe(criterion)))];
    }

    /// <summary>Show the exact command and the requirement together before approval and in the evidence.</summary>
    public static string Describe(AcceptanceCriterion criterion) =>
        criterion.Id.Length == 0 ? criterion.Description
        : criterion.IsTest ? $"{criterion.Id} [test] {criterion.Description} (`{criterion.Command}`{(criterion.PassesBefore ? ", passes before the change too" : "")})"
        : $"{criterion.Id} [human] {criterion.Description}";

    /// <summary>Sentences and explicit human criteria remain review reminders.</summary>
    private static Finding Criterion(ChangeRecord record, string criterion) =>
        new("C1.acceptance", Severities.Report, new Location(record.Path, 0), $"C1.acceptance: the change must satisfy: {criterion}. The gate does not verify this criterion.")
        {
            Fingerprint = $"C1.acceptance|{record.Path}|{criterion}",
        };

    /// <summary>
    /// The digest an approval signs: every field of the record except the approval itself. Each value is written
    /// with its length in front, so no value can be shaped to read as two, and the tests to modify and the tests
    /// to delete are separate fields, so moving a test from one list to the other changes the digest.
    /// </summary>
    public static string Digest(ChangeRecord record)
    {
        var delta = record.Delta;
        var modified = record.DeclaredTests.Except(record.DeletedTests).ToList();
        var descriptions = record.Acceptance.Select(item => item.Description).ToList();
        var fields = new[] { [record.Id], record.Reasons, [record.Actor], Edges(delta.Add), Edges(delta.Remove), modified, record.DeletedTests, descriptions };
        if (record.Acceptance.Any(item => item.Id.Length > 0))
        {
            // Extra length-framed fields bind verification to each position, preserving old sentence-only digests.
            fields = [.. fields, .. record.Acceptance.Select(item => new[] { item.Id, item.Type, item.Command })];
        }

        var guards = record.Acceptance.Where(item => item.PassesBefore).Select(item => item.Id).ToList();
        if (guards.Count > 0)
        {
            fields = [.. fields, guards];
        }

        if (record.Replaces.Count > 0)
        {
            fields = [.. fields, .. record.Replaces.Select(replaced => new[] { "replaces", replaced.Check, replaced.Because })];
        }

        var text = string.Concat(fields.Select(field => $"[{field.Count}]" + string.Concat(field.Select(value => $"{value.Length}:{value}"))));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    /// <summary>Whether the record carries an approval that holds: by someone who is not an implementer, of the fields as they are now.</summary>
    public static bool Approved(Config config, ChangeRecord record) =>
        record.Approval is { } approval && !config.Implementers.Contains(approval.Approver) && approval.Digest == Digest(record);

    /// <summary>What is missing from the record itself, whoever approves it.</summary>
    public static IReadOnlyList<string> Lacks(ChangeRecord record) =>
        Problems(record).Select(problem => problem.Message).ToList();

    /// <summary>What a record still lacks before an agent may start on it.</summary>
    public static IReadOnlyList<string> Unready(Config config, ChangeRecord record) =>
        [.. Lacks(record),
            .. config.RequireHumanApproval && !Approved(config, record) ? new[] { $"It is {Status(config, record)}." } : []];

    /// <summary>Where a record stands, in words, for the list a human reads before approving.</summary>
    public static string Status(Config config, ChangeRecord record) =>
        record.Approval is not { } approval ? (config.RequireHumanApproval ? "proposed, waits for approval" : "approval optional")
        : Approved(config, record) ? $"approved by {approval.Approver} on {approval.At}"
        : !config.RequireHumanApproval ? "invalid approval, approval optional"
        : config.Implementers.Contains(approval.Approver) ? $"approval by implementer '{approval.Approver}' does not count, waits for approval"
        : $"edited after {approval.Approver} approved it on {approval.At}, waits for a new approval";

    private static IEnumerable<(string Rule, string Message)> Problems(ChangeRecord record)
    {
        if (record.Reasons.Count != 1 || !Taxonomy.Contains(record.Reasons[0]))
        {
            yield return ("C1.reason", $"`reason` holds {record.Reasons.Count} values ({string.Join(", ", record.Reasons.DefaultIfEmpty("none"))}), required exactly 1 of {string.Join(", ", Taxonomy)}. A change with two reasons is two changes.");
        }

        if (string.IsNullOrWhiteSpace(record.Actor))
        {
            yield return ("C1.actor", "`actor` is empty. Name who asked for the change.");
        }
    }

    private static IEnumerable<(string Rule, string Message)> ApprovalProblems(Config config, ChangeRecord record)
    {
        if (record.Approval is not { } approval)
        {
            yield return ("C1.approval", $"the record is a proposal: there is no `approval` block. Someone other than the implementer reads it, runs `c-lean change approve {record.Id}` and commits the file before implementation starts.");
            yield break;
        }

        if (config.Implementers.Contains(approval.Approver))
        {
            yield return ("C1.approval", $"`approval.approver` is '{approval.Approver}', which gate.yaml lists under `implementers`. Someone else must approve.");
        }

        if (approval.Digest != Digest(record))
        {
            yield return ("C1.edited", $"`approval.digest` is {approval.Digest} and the record's fields now hash to {Digest(record)}: the record was edited after {approval.Approver} approved it on {approval.At}. Have it approved again.");
        }
    }

    /// <summary>
    /// The implementer may propose a record, and only a human approves one. An approval block is text anyone
    /// can write, so it counts only when the last commit that changed the record is not the implementer's.
    /// </summary>
    private static IEnumerable<(string Rule, string Message)> CommitProblems(CheckInput input, ChangeRecord record)
    {
        if (record.Approval is null)
        {
            yield break;
        }

        if (record.Uncommitted)
        {
            yield return ("C1.approval", "the approved record differs from HEAD. Have a non-implementer commit the approval before implementation.");
            yield break;
        }

        var last = input.Change.Commits.LastOrDefault(commit => commit.Paths.Contains(record.Path));
        if (last is not null && input.Config.Implements(last))
        {
            yield return ("C1.approval", $"commit {last.Id} by implementer '{input.Config.Implementer(last)}' is the last to change the record, and the record carries an approval. An approval counts when the approver commits it: the implementer proposes a record without an `approval` block, and someone else runs `c-lean change approve {record.Id}` and commits the file.");
        }
    }

    private static IReadOnlyList<string> Edges(IReadOnlyList<ComponentEdge> edges) =>
        edges.Select(edge => $"{edge.From}>{edge.To}").Order().ToList();
}
