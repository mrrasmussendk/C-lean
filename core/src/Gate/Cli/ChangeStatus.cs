using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>`c-lean change list` and `c-lean change show`: what is proposed, what is approved, and what a record says.</summary>
internal static class ChangeStatus
{
    private const string Extension = ".yaml";

    public static int List(IReadOnlyList<string> arguments)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var config = InputReader.Config(root);
        var records = Files.In(Path.Combine(root, Layout.Records)).Where(path => path.EndsWith(Extension)).Select(path => Existing(root, Path.GetFileNameWithoutExtension(path))).ToList();
        var waiting = records.Where(record => config.RequireHumanApproval && !C1ChangeRecord.Approved(config, record)).ToList();
        var policy = config.RequireHumanApproval ? $"{waiting.Count} waiting for approval" : "human approval optional";
        Surroundings.Print($"Change records in {Layout.Records}/: {records.Count} ({policy})");
        foreach (var record in waiting.Concat(records.Except(waiting)))
        {
            Surroundings.Print($"  {record.Id,-IdWidth}  {C1ChangeRecord.Status(config, record)}");
        }

        Surroundings.Print(waiting.Count > 0
            ? "`c-lean change show <id>` prints a record; `c-lean change approve <id>` approves it, by someone who is not an implementer."
            : "`c-lean change new <id>` starts a record. Commit it before implementation.");
        ReviewNotice(config);
        return C6Hardening.Passed;
    }

    public static int Show(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var config = InputReader.Config(root);
        var record = Existing(root, ChangeCommands.Id(words));
        foreach (var line in Summary(record).Append($"  status      {C1ChangeRecord.Status(config, record)}"))
        {
            Surroundings.Print(line);
        }

        ReviewNotice(config);
        return C6Hardening.Passed;
    }

    public static void ReviewNotice(Config config)
    {
        if (config.Approvals is not null)
        {
            Surroundings.Print("These approvals cover proposals. The gate also verifies GitHub reviews of the final PR commit.");
        }
    }

    /// <summary>The record of a change id, or a failure that says how to start one.</summary>
    public static ChangeRecord Existing(string root, string id)
    {
        var path = Path.Combine(root, Layout.Record(id));
        return Files.Exists(path) ? Documents.Read(path, text => ChangeText.Record(path, text)) : throw new GateFailure($"{path}: there is no such change record. `c-lean change new {id}` creates it.");
    }

    /// <summary>What a record commits the change to, for the person who decides whether to approve it.</summary>
    public static IReadOnlyList<string> Summary(ChangeRecord record) =>
    [
        record.Path,
        $"  reason      {string.Join(", ", record.Reasons.DefaultIfEmpty("none"))}",
        $"  actor       {(record.Actor.Length > 0 ? record.Actor : "none")}",
        .. Listed("must do", record.Acceptance.Select(C1ChangeRecord.Describe)),
        .. Listed("replaces", record.Replaces.Select(replaced => $"{replaced.Check}: {replaced.Because}")),
        .. Listed("adds edge", record.Delta.Add.Select(Edge)),
        .. Listed("drops edge", record.Delta.Remove.Select(Edge)),
        .. Listed("edits test", record.DeclaredTests.Except(record.DeletedTests)),
        .. Listed("drops test", record.DeletedTests),
    ];

    private static IEnumerable<string> Listed(string label, IEnumerable<string> values) =>
        values.Select(value => $"  {label,-LabelWidth}  {value}");

    private static string Edge(ComponentEdge edge) => $"{edge.From} -> {edge.To}";

    private const int IdWidth = 24;
    private const int LabelWidth = 10;
}
