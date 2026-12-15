using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>`c-lean change new`, `c-lean change approve` and `c-lean conflict`. Anyone starts a record; only a human approves one.</summary>
internal static class ChangeCommands
{
    private const string ApprovalKey = "\napproval:";

    public static int New(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var path = Path.Combine(Options.Value(arguments, Options.RootOption, Options.Here), Layout.Record(Id(words)));
        if (Files.Exists(path))
        {
            throw new GateFailure($"{path}: a change record with this id exists. Choose another id.");
        }

        Files.Write(path, Templates.ChangeRecord.Replace("{id}", Id(words)));
        Surroundings.Print($"wrote {path}");
        Surroundings.Print(Guide.AfterNewChange(Id(words)));
        return C6Hardening.Passed;
    }

    public static int Approve(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var config = InputReader.Config(root);
        var approver = config.Approvals is { } policy ? GitHubReviews.Approver(root, policy) : GitChange.UserName(root);
        if (config.Implementers.Contains(approver))
        {
            Surroundings.PrintError($"c-lean: approval refused: git user.name is '{approver}', which gate.yaml lists under `implementers`. An implementer proposes a change record; someone else approves it. Commit the record without an approval and ask a human to run `c-lean change approve {Id(words)}`.");
            return C6Hardening.Blocked;
        }

        var record = ChangeStatus.Existing(root, Id(words));
        var approved = Documents.Read(record.Path, text => ApprovedRecord(record, text, approver));
        Files.Write(record.Path, approved);
        foreach (var line in ChangeStatus.Summary(record).Concat(Guide.AfterApproval(approver, Unmodelled(root, record))))
        {
            Surroundings.Print(line);
        }

        ChangeStatus.ReviewNotice(config);
        return C6Hardening.Passed;
    }

    private static string ApprovedRecord(ChangeRecord record, string text, string approver)
    {
        var body = ChangeText.Proposal(text);
        var login = approver.Replace("'", "''");
        var digest = C1ChangeRecord.Digest(record);
        var approved = $"{body}{ApprovalKey}\n  approver: '{login}'\n  at: {Surroundings.Today()}\n  digest: {digest}\n";
        var parsed = ChangeText.Record(record.Path, approved);
        return parsed.Approval?.Approver == approver && parsed.Approval.Digest == digest && C1ChangeRecord.Digest(parsed) == digest
            ? approved : throw new GateFailure($"Cannot preserve the change record and approval in {record.Path}. Check its YAML and your identity.");
    }

    public static int Conflict(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var path = Path.Combine(Options.Value(arguments, Options.RootOption, Options.Here), $"{C6Hardening.ConflictDirectory}{Surroundings.Stamp()}.yaml");
        var text = string.Join(' ', words).Replace("\"", "'");
        Files.Write(path, $"filed: {Surroundings.Today()}\nconflict: \"{text}\"\n");
        Surroundings.Print($"conflict filed in {path}; the change waits for a human");
        return C6Hardening.ConflictFiled;
    }

    /// <summary>The edges the record adds that architecture.yaml does not allow yet: the approver adds them to the model.</summary>
    private static IReadOnlyList<ComponentEdge> Unmodelled(string root, ChangeRecord record) =>
        record.Delta.Add.Except(Documents.Read(Path.Combine(root, Layout.Architecture), ConfigText.Architecture).Edges).ToList();

    public static string Id(IReadOnlyList<string> words) =>
        words.Count > 0 ? words[0] : throw new GateFailure("the change id is missing. Usage: c-lean change new|show|approve <id>");
}
