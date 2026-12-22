using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;

namespace Gate.Cli;

/// <summary>Validates declarations without native snapshots or running repository commands.</summary>
internal static class PolicyCommand
{
    public static int Run(IReadOnlyList<string> arguments)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        InputReader.Config(root);
        var architecture = InputReader.Architecture(root);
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
