using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>Builds the input of `c-lean check` from the files in the repository.</summary>
internal static class InputReader
{
    /// <summary>The base tree is a checkout of the base of the change, for what must be measured there; empty when there is none.</summary>
    public static CheckInput Read(string root, ChangeSet change, string baseTree = "")
    {
        var config = Config(root);
        Documents.Require(Path.Combine(root, Layout.Architecture), Malformed.Architecture);
        var architecture = Documents.Read(Path.Combine(root, Layout.Architecture), ConfigText.Architecture);
        SnapshotReader.Require(Path.Combine(root, Layout.HeadOut), config.Languages);
        var revisions = new Revisions(
            SnapshotReader.Read(Path.Combine(root, Layout.BaseOut), config.Languages),
            SnapshotReader.Read(Path.Combine(root, Layout.HeadOut), config.Languages));
        return new CheckInput(config, architecture, change, revisions)
        {
            Records = Records(root, change),
            Protected = Protected(root),
            Custom = RuleFiles.Evidence(root, config, change),
            Fitness = FitnessFiles.Evidence(root, baseTree, change),
        };
    }

    /// <summary>A configuration that names no package command, for finding the installed packages before there is a gate.yaml.</summary>
    public static readonly Config Unpinned = ConfigText.Config("");

    /// <summary>What the repository adds to the gate, for the commands that list and explain it.</summary>
    public static Extensions Extensions(string root) =>
        new(RuleFiles.Load(root), FitnessFiles.Load(root));

    public static Config Config(string root)
    {
        var path = Path.Combine(root, Layout.Config);
        if (!Files.Exists(path))
        {
            throw new GateFailure($"{path}: the file does not exist. Run `c-lean init` in the repository root, or pass --root.");
        }

        Documents.Require(path, Malformed.Config);
        return Documents.Read(path, ConfigText.Config);
    }

    public static ChangeSet OfflineChange(string root) =>
        Documents.Read(Path.Combine(root, Layout.ChangeSet), ChangeText.ChangeSet);

    private static IReadOnlyList<ChangeRecord> Records(string root, ChangeSet change) =>
        change.Commits.SelectMany(commit => commit.Paths)
            .Where(path => path.StartsWith(C1ChangeRecord.Directory) && path.EndsWith(".yaml"))
            .Distinct()
            .Where(path => Files.Exists(Path.Combine(root, path)))
            .Select(path => Documents.Read(Path.Combine(root, path), text => ChangeText.Record(path, text)))
            .ToList();

    public static ProtectedData Protected(string root) =>
        new(Documents.Read(Path.Combine(root, Layout.Baseline), ChangeText.Fingerprints), Documents.Read(Path.Combine(root, Layout.Acknowledged), ChangeText.Fingerprints))
        {
            MutationIgnore = Documents.Read(Path.Combine(root, Layout.MutationIgnore), text => ChangeText.Patterns(text, "ignore")),
            Waivers = Documents.Read(Path.Combine(root, Layout.Waivers), text => ChangeText.Patterns(text, "waivers")),
            Lock = Documents.Read(Path.Combine(root, Layout.Lock), ChangeText.Lock),
        };
}
