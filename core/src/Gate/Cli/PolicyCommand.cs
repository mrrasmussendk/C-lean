using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>Validates declarations without native snapshots or running repository commands.</summary>
internal static class PolicyCommand
{
    public static int Run(IReadOnlyList<string> arguments)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        InputReader.Config(root);
        var path = Path.Combine(root, Layout.Architecture);
        Documents.Require(path, Malformed.Architecture);
        var architecture = Documents.Read(path, ConfigText.Architecture);
        var policies = FitnessFiles.Load(root);
        var findings = PolicyConsistency.Definitions(architecture, policies, []);
        foreach (var line in Report.Lines(root, [.. findings, .. PolicyConsistency.MissingBases(policies, [])]))
        {
            Surroundings.Print(line);
        }

        Surroundings.Print("c-lean: declaration checks complete; ratchets need base measurements; arbitrary rule programs are not modeled");
        return findings.Count == 0 ? 0 : 1;
    }
}
