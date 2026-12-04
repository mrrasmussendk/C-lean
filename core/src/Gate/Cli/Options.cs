using Gate.Effects;

namespace Gate.Cli;

internal sealed record CommandLine(IReadOnlyList<string> Arguments, IReadOnlyList<string> Words, IReadOnlyList<string> Names);

/// <summary>Parse options once, rejecting typos and missing values before a handler can have effects.</summary>
internal static class Options
{
    public const string RootOption = "--root";
    public const string Here = ".";
    private const int OptionParts = 2;

    public static string Value(IReadOnlyList<string> arguments, string name, string fallback)
    {
        var index = arguments.ToList().IndexOf(name);
        return index >= 0 && index + 1 < arguments.Count ? arguments[index + 1] : fallback;
    }

    public static bool Has(IReadOnlyList<string> arguments, string name) => arguments.Contains(name);

    public static CommandLine Read(IReadOnlyList<string> arguments)
    {
        var normalized = new List<string>();
        var words = new List<string>();
        var names = new List<string>();
        for (var index = 0; index < arguments.Count; index++)
        {
            var token = arguments[index] == "-h" ? "--help" : arguments[index];
            if (token == "--")
            {
                words.AddRange(arguments.Skip(index + 1));
                break;
            }
            if (!token.StartsWith('-'))
            {
                words.Add(token);
                continue;
            }
            var parts = token.Split('=', OptionParts);
            var option = CommandCatalogue.AllOptions.FirstOrDefault(option => option.Name == parts[0])
                ?? throw new GateFailure($"unknown option '{parts[0]}'. Run `c-lean help` or `c-lean <command> --help`.");
            if (names.Contains(option.Name))
            {
                throw new GateFailure($"{option.Name} was supplied more than once. Give it once.");
            }
            names.Add(option.Name);
            normalized.Add(option.Name);
            normalized.AddRange(OptionValue(option, parts, arguments, index));
            index += option.Value.Length > 0 && parts.Length == 1 ? 1 : 0;
        }
        return new CommandLine(normalized, words, names);
    }

    private static IReadOnlyList<string> OptionValue(CommandOption option, string[] parts, IReadOnlyList<string> arguments, int index)
    {
        if (option.Value.Length == 0)
        {
            return parts.Length == 1 ? [] : throw new GateFailure($"{option.Name} is a switch and takes no value.");
        }
        var value = parts.Length > 1 ? parts[1] : arguments.Skip(index + 1).FirstOrDefault("");
        return value.Length > 0 && !value.StartsWith('-') ? [value]
            : throw new GateFailure($"{option.Name} needs <{option.Value}>. Example: c-lean check --root . --base origin/main");
    }

    public static void Require(CommandEntry command, CommandLine line, IReadOnlyList<string> rest)
    {
        var allowed = CommandCatalogue.Global.Concat(command.Options).Select(option => option.Name).ToHashSet();
        var unknown = line.Names.Where(name => !allowed.Contains(name)).ToList();
        if (unknown.Count > 0 || rest.Count < (command.Operand.Length > 0 ? 1 : 0) || rest.Count > (command.Operand.Length > 0 ? command.MaximumWords : 0))
        {
            throw new GateFailure($"invalid arguments for '{command.Name}'{(unknown.Count > 0 ? $": {string.Join(", ", unknown)}" : "")}. Usage: {command.Usage}. Run `c-lean {command.Name} --help`.");
        }
        if (Has(line.Arguments, "--file") && line.Names.Any(name => name is "--stage" or "--offline" or "--base"))
        {
            throw new GateFailure("--file is a separate fast check. Use it without --stage, --offline or --base.");
        }
    }
}
