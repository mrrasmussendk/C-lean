using Gate.Effects;

namespace Gate.Collect;

/// <summary>A command a repository names in a rule or a fitness function, as a call the gate can start.</summary>
internal static class OwnCommand
{
    /// <summary>
    /// The command is a program and its arguments, split at spaces: no shell reads it, so a pipe belongs in a
    /// script. A program with a slash in it is taken from the directory the command runs in.
    /// </summary>
    public static ProcessCall Call(string directory, string command)
    {
        var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var program = words[0].Contains('/') ? Files.Absolute(Path.Combine(directory, words[0])) : words[0];
        return new ProcessCall(program, words.Skip(1).ToList(), directory);
    }
}
