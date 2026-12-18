using Gate.Effects;

namespace Gate.Cli;

internal static class UpdateCommand
{
    public static int Run(IReadOnlyList<string> arguments)
    {
        var directory = Surroundings.InstallDirectories().First();
        var updater = Path.Combine(directory, "update");
        if (!Files.Exists(Path.Combine(directory, "update.conf")) || !Files.Exists(updater))
        {
            throw new GateFailure("Updates require a standalone installation tracking latest. Run install.sh without GATE_VERSION, GATE_REF or GATE_ARCHIVE to enable them.");
        }

        var mode = Options.Has(arguments, "--check") ? "--check" : "--update";
        var result = Processes.Run(new ProcessCall("/bin/sh", [updater, mode], directory));
        if (result.ExitCode != 0)
        {
            throw new GateFailure(result.Error.Trim());
        }

        Surroundings.Print(result.Output.Trim());
        return 0;
    }
}
