using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>Loads the fitness functions a repository adds under .gate/fitness and measures them.</summary>
internal static class FitnessFiles
{
    private const string Extension = ".yaml";

    /// <summary>Every fitness function, checked. A file that cannot be used fails the gate and says why.</summary>
    public static IReadOnlyList<FitnessFunction> Load(string root) =>
        Files.In(Path.Combine(root, Layout.Fitness)).Where(path => path.EndsWith(Extension)).Select(path => Read(root, path)).ToList();

    /// <summary>
    /// The functions that are on and that the change concerns, each measured in the repository, and in the
    /// checkout of the base when it has a ratchet. Without a checkout of the base (`--offline`) a ratchet has
    /// nothing to compare with and only the fixed limits are judged.
    /// </summary>
    public static IReadOnlyList<FitnessEvidence> Evidence(string root, string baseTree, ChangeSet change)
    {
        var touched = change.Commits.SelectMany(commit => commit.Paths).Distinct().ToList();
        return Load(root)
            .Where(function => function.Severity != Severities.Off)
            .Where(function => function.Files.Count == 0 || touched.Any(path => Glob.MatchesAny(function.Files, path)))
            .Select(function => new FitnessEvidence(function, Measured(root, function))
            {
                Base = function.Ratchet.Length > 0 && baseTree.Length > 0 ? FitnessText.Measurement(Run(baseTree, function).Output) : null,
            })
            .ToList();
    }

    /// <summary>The number the function measures in a directory now. A command that does not print one fails the gate.</summary>
    public static double Measured(string root, FitnessFunction function)
    {
        var result = Run(root, function);
        var reason = result.ExitCode != 0 ? $"failed with exit code {result.ExitCode}: {result.Error.Trim()}" : $"printed `{FitnessText.LastLine(result.Output)}` as its last line, which is not a number";
        return result.ExitCode == 0 && FitnessText.Measurement(result.Output) is { } number
            ? number
            : throw new GateFailure($"{Layout.Fitness}/{function.Id}{Extension}: the command `{function.Command}` {reason}. A fitness command exits 0 and prints the measurement, a number, as the last line of its output.");
    }

    /// <summary>A measurement of the base counts only when the command succeeded there; a base that cannot be measured has no number.</summary>
    private static ProcessResult Run(string directory, FitnessFunction function)
    {
        var call = OwnCommand.Call(directory, function.Command) with
        {
            Variables = new Dictionary<string, string> { ["GATE_FITNESS"] = function.Id },
            TimeoutSeconds = function.TimeoutSeconds,
        };
        var result = Processes.Run(call);
        return result.ExitCode == 0 ? result : result with { Output = "" };
    }

    private static FitnessFunction Read(string root, string path)
    {
        var id = Path.GetFileNameWithoutExtension(path);
        if (Files.Exists(Path.Combine(root, Layout.Rules, $"{id}{Extension}")))
        {
            throw new GateFailure($"{path}: '{id}' is also the ID of a rule in {Layout.Rules}. A finding names one thing: give the fitness function another ID.");
        }

        Documents.Require(path, text => FitnessText.Problems(id, text));
        return Documents.Read(path, FitnessText.Function);
    }
}
