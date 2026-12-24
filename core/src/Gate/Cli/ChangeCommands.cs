using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>`c-lean change new`, `c-lean change approve` and `c-lean conflict`. Anyone starts a record; only a human approves one.</summary>
internal static class ChangeCommands
{
    public static int New(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var id = Id(words);
        var path = Path.Combine(root, Layout.Record(id));
        if (Files.Exists(path))
        {
            throw new GateFailure($"{path}: a change record with this id exists. Choose another id.");
        }

        var config = Files.Exists(Path.Combine(root, Layout.Config)) ? InputReader.Config(root) : InputReader.Unpinned;
        Files.Write(path, Templates.ChangeRecord.Replace("{id}", id.Replace("'", "''")));
        Surroundings.Print($"wrote {path}");
        Surroundings.Print(Guide.AfterNewChange(id, config));
        return C6Hardening.Passed;
    }

    public static int Approve(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var id = Id(words);
        var config = InputReader.Config(root);
        var approver = config.Approvals is { } policy ? GitHubReviews.Approver(root, policy) : GitChange.UserName(root);
        if (string.IsNullOrWhiteSpace(approver))
        {
            throw new GateFailure("Set git user.name before approving a change.");
        }

        if (config.Implementers.Contains(approver))
        {
            Surroundings.PrintError($"c-lean: approval refused: git user.name is '{approver}', which gate.yaml lists under `implementers`. An implementer proposes a change record; someone else approves it. Commit the record without an approval and leave approval to a non-implementer.");
            return C6Hardening.Blocked;
        }

        var record = ChangeStatus.Existing(root, id);
        var unmodelled = Unmodelled(root, record);
        var approval = new Approval(approver, Surroundings.Today(), C1ChangeRecord.Digest(record));
        var updated = Documents.Read(record.Path, text => Signed(record.Path, text, approval));
        Files.Write(record.Path, updated);
        foreach (var line in ChangeStatus.Summary(record).Concat(Guide.AfterApproval(approver, unmodelled)))
        {
            Surroundings.Print(line);
        }

        ChangeStatus.ReviewNotice(config);
        return C6Hardening.Passed;
    }

    private static string Signed(string path, string text, Approval approval)
    {
        var updated = ChangeText.WithApproval(text, approval);
        var signed = ChangeText.Record(path, updated);
        return signed.Approval == approval && C1ChangeRecord.Digest(signed) == approval.Digest
            ? updated : throw new GateFailure($"{path}: the approval could not be saved without changing the record.");
    }

    public static int Conflict(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var conflict = Scope(root, Options.Value(arguments, "--rule", ""), Options.Value(arguments, FileCheck.Option, ""));
        var directory = Path.Combine(root, Layout.Conflicts);
        var path = Path.Combine(directory, $"{Surroundings.Stamp()}-{Files.Count(directory) + 1}.yaml");
        Files.Write(path, ConflictText.Record(conflict, Surroundings.Today(), string.Join(' ', words)));
        Surroundings.Print($"conflict filed in {path}; the change waits for a human");
        return C6Hardening.ConflictFiled;
    }

    /// <summary>The findings about architecture.yaml that an agent meets when it finishes.</summary>
    private static readonly IReadOnlyList<string> ArchitectureRules =
        [C2ArchitectureDelta.UnmappedRule, C2ArchitectureDelta.UndeclaredRule, ProjectStructure.UnexpectedRule];

    /// <summary>What a conflict is about: one rule in one file, or the task as a whole, which excuses no finding.</summary>
    private static Conflict Scope(string root, string rule, string file)
    {
        if (rule.Length == 0 && file.Length == 0)
        {
            return new Conflict("", "");
        }

        if (rule.Length == 0 || file.Length == 0)
        {
            throw new GateFailure("--rule and --file go together: a conflict is about one rule in one file. Example: c-lean conflict \"the framework requires this signature\" --rule SZ04 --file src/handler.py");
        }

        // The path of a missing part is the pattern that nothing matches.
        if (rule == ProjectStructure.MissingRule)
        {
            return new Conflict(rule, file);
        }

        var path = Files.Relative(root, file);
        return !ArchitectureRules.Contains(rule) && RuleTable.Entries.All(entry => entry.Id != rule) ? throw new GateFailure($"--rule {rule}: there is no such built-in rule. Run `c-lean rules` for the IDs.")
            : !Files.Exists(Path.Combine(root, path)) ? throw new GateFailure($"--file {file}: there is no such file under {Files.Absolute(root)}.")
            : new Conflict(rule, path);
    }

    /// <summary>The edges the record adds that architecture.yaml does not allow yet: the approver adds them to the model.</summary>
    private static IReadOnlyList<ComponentEdge> Unmodelled(string root, ChangeRecord record) =>
        record.Delta.Add.Except(Documents.Read(Path.Combine(root, Layout.Architecture), ConfigText.Architecture).Edges).ToList();

    public static string Id(IReadOnlyList<string> words) =>
        words.Count > 0 && !string.IsNullOrWhiteSpace(words[0]) && !words[0].Any(c => c is '/' or '\\' || char.IsControl(c))
            ? words[0] : throw new GateFailure("Use a nonempty change id without path separators or control characters.");
}
