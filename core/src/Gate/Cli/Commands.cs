namespace Gate.Cli;

/// <summary>Resolve the longest registered command, validate its input, then call its handler.</summary>
internal static class Commands
{
    public static int Run(IReadOnlyList<string> arguments)
    {
        var line = Options.Read(arguments);
        if (Options.Has(line.Arguments, "--version"))
        {
            return Guide.Version();
        }

        var words = line.Words.FirstOrDefault() == "help" ? line.Words.Skip(1).ToList() : line.Words;
        var command = CommandCatalogue.Entries.OrderByDescending(entry => entry.Name.Length)
            .FirstOrDefault(entry => words.Take(entry.Name.Split(' ').Length).SequenceEqual(entry.Name.Split(' ')));
        if (words.Count == 0 || line.Words.FirstOrDefault() == "help" || Options.Has(line.Arguments, "--help"))
        {
            return Guide.Help(line.Arguments, command is null ? words : command.Name.Split(' '));
        }

        if (command is null)
        {
            return Guide.Group(line.Arguments, string.Join(' ', words));
        }

        var rest = words.Skip(command.Name.Split(' ').Length).ToList();
        Options.Require(command, line, rest);
        return command.Run(line.Arguments, rest);
    }
}
