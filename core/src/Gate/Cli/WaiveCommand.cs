using System.Text.Encodings.Web;
using System.Text.Json;
using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>`c-lean tests waive`: a human accepts one surviving mutant that no test can tell from the code.</summary>
internal static class WaiveCommand
{
    public const string Because = "--because";
    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private const string Heading = "waivers:";

    public static int Run(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var reason = Options.Value(arguments, Because, "");
        var config = InputReader.Config(root);
        var approver = GitChange.UserName(root);
        if (approver.Length == 0 || reason.Length == 0)
        {
            throw new GateFailure($"A waiver names who gives it and why. Set git user.name and pass {Because} \"<why no test can fail for the mutant>\".");
        }

        if (config.Implementers.Contains(approver))
        {
            Surroundings.PrintError($"c-lean: waiver refused: git user.name is '{approver}', which gate.yaml lists under `implementers`. Tell a human why no test can fail for the mutant; they decide.");
            return C6Hardening.Blocked;
        }

        var mutant = Survivor(root, config, words[0]);
        var path = Path.Combine(root, Layout.Waivers);
        Files.Write(path, Added(path, Entry(mutant, approver, reason)));
        Surroundings.Print($"waived {mutant.Id} in {Layout.Waivers}: it holds for this change on this line only. Commit the file.");
        return C6Hardening.Passed;
    }

    private static Mutant Survivor(string root, Config config, string id)
    {
        var known = config.Languages.Select(language => Path.Combine(root, Layout.HeadOut, language, "mutation.json"))
            .SelectMany(path => Documents.Read(path, MutationText.Mutants))
            .Where(mutant => mutant.Status == Mutation.Survived).ToList();
        var mutant = known.FirstOrDefault(mutant => mutant.Id == id)
            ?? throw new GateFailure($"'{id}' is no surviving mutant of the last check. {(known.Count > 0 ? $"These are: {string.Join(", ", known.Select(mutant => mutant.Id))}." : "It left none.")}");
        return mutant.Code.Length > 0 ? mutant : throw new GateFailure($"The last check did not save the source line of '{id}'. Run `c-lean check` again.");
    }

    private static string Added(string path, string entry)
    {
        var text = Files.Read(path).TrimEnd();
        text = text == $"{Heading} []" ? Heading : text;
        var indent = text.Split('\n').Where(line => line.TrimStart().StartsWith("- ")).Select(line => line[..line.IndexOf('-')]).FirstOrDefault("");
        entry = string.Join('\n', entry.Split('\n').Select(line => line.Length > 0 ? indent + line : line));
        var updated = $"{(text.Length > 0 ? text : Heading)}\n{entry}";
        var before = Documents.Read(path, content => ChangeText.Patterns(content, "waivers")).Count;
        return Count(updated) == before + 1 ? updated
            : throw new GateFailure($"{path}: the waiver could not be added at the end. Make `waivers` the last key, as a block list, or add this entry yourself:\n{entry}");
    }

    private static int Count(string text)
    {
        try
        {
            return ChangeText.Patterns(text, "waivers").Count;
        }
        catch (Exception problem) when (Malformed.IsSyntax(problem))
        {
            return -1;
        }
    }

    /// <summary>A JSON string is a YAML string, whatever the source line holds.</summary>
    private static string Entry(Mutant mutant, string approver, string reason) =>
        $"""
        - path: {JsonSerializer.Serialize(mutant.File, Readable)}
          mutator: {mutant.Mutator}
          code: {JsonSerializer.Serialize(mutant.Code, Readable)}
          replacement: {JsonSerializer.Serialize(mutant.Replacement, Readable)}
          approver: {JsonSerializer.Serialize(approver, Readable)}
          reason: {JsonSerializer.Serialize(reason, Readable)}

        """;
}
