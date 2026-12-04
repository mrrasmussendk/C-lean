using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>Runs identical examples against every registered implementation through a JSON stdin/stdout protocol.</summary>
internal static class ContractFiles
{
    public const string Manifest = ".gate/contracts.yaml";

    public static IReadOnlyList<Finding> Evidence(string root)
    {
        if (!Files.Exists(Path.Combine(root, Manifest)))
        {
            return [];
        }

        var suite = Documents.Read(Path.Combine(root, Manifest), BehaviorText.Suite);
        var cases = Documents.Read(Path.Combine(root, ApiFiles.Manifest), BehaviorText.Cases);
        return suite.Implementations.SelectMany(implementation => cases.Select(test => Run(root, suite.TimeoutSeconds, implementation, test)))
            .Where(finding => finding is not null).Cast<Finding>().ToList();
    }

    private static Finding? Run(string root, double timeout, ContractRunner implementation, BehaviorCase test)
    {
        var result = Processes.Run(OwnCommand.Call(root, implementation.Command) with { Input = test.Input + "\n", TimeoutSeconds = timeout });
        return result.ExitCode == 0 && BehaviorText.Matches(test.Expected, result.Output) ? null
            : Blocking.At("API.behavior", new Location(Manifest, 0), $"{implementation.Name} failed shared example {test.Operation}: input {test.Input}; expected {test.Expected}; exit {result.ExitCode}; output {result.Output.Trim()}; error {result.Error.Trim()}.");
    }
}
