using Gate.Collect;
using Gate.Effects;

namespace Gate.Cli;

internal static class ContractCommand
{
    public static int Run(IReadOnlyList<string> arguments)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        if (!Files.Exists(Path.Combine(root, ContractFiles.Manifest)))
        {
            throw new GateFailure($"{ContractFiles.Manifest}: declare implementations to run against examples in {ApiFiles.Manifest}. See docs/theory.md for the protocol.");
        }

        var findings = ContractFiles.Evidence(root);
        foreach (var line in Report.Lines(root, findings))
        {
            Surroundings.Print(line);
        }

        Surroundings.Print($"c-lean: shared contract examples {(findings.Count == 0 ? "passed for every implementation" : "failed")}; examples do not prove all behavior");
        return findings.Count == 0 ? 0 : 1;
    }
}
