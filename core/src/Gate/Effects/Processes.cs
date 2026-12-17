using System.Diagnostics;

namespace Gate.Effects;

internal sealed record ProcessCall(string Command, IReadOnlyList<string> Arguments, string Directory)
{
    public string Input { get; init; } = "";

    public IReadOnlyDictionary<string, string> Variables { get; init; } = new Dictionary<string, string>();

    /// <summary>Zero waits without limit.</summary>
    public double TimeoutSeconds { get; init; }
}

internal sealed record ProcessResult(int ExitCode, string Output, string Error);

/// <summary>Starts git, the native packages and the judge command.</summary>
internal static class Processes
{
    public const int TimedOut = 124;

    private const int InputFailed = 125;
    private const int CannotStart = 127;
    private const int MillisecondsPerSecond = 1000;

    /// <summary>A command that cannot be started answers like a shell would: exit code 127.</summary>
    public static ProcessResult Run(ProcessCall call)
    {
        try
        {
            return Start(call);
        }
        catch (System.ComponentModel.Win32Exception missing)
        {
            return new ProcessResult(CannotStart, "", $"cannot start {call.Command}: {missing.Message}");
        }
    }

    private static ProcessResult Start(ProcessCall call)
    {
        var start = new ProcessStartInfo(call.Command)
        {
            WorkingDirectory = call.Directory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in call.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // Only the GitHub API call receives the review credential, under GH_TOKEN.
        start.Environment.Remove("CLEAN_GITHUB_TOKEN");
        foreach (var variable in call.Variables)
        {
            start.Environment[variable.Key] = variable.Value;
        }

        using var process = Process.Start(start) ?? throw new GateFailure($"cannot start {call.Command}");
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        var input = Send(process.StandardInput, call.Input);
        var limit = call.TimeoutSeconds > 0 ? (int)(call.TimeoutSeconds * MillisecondsPerSecond) : Timeout.Infinite;
        if (!process.WaitForExit(limit))
        {
            process.Kill(entireProcessTree: true);
            return new ProcessResult(TimedOut, "", $"{call.Command} was stopped after {call.TimeoutSeconds:0} s");
        }

        return input.Result.Length == 0
            ? new ProcessResult(process.ExitCode, output.Result, error.Result)
            : new ProcessResult(InputFailed, output.Result, $"cannot send input to {call.Command} (exit {process.ExitCode}): {input.Result}. {error.Result}");
    }

    /// <summary>A command may close stdin early. Report the failed delivery to the caller, even if the command exits zero.</summary>
    private static async Task<string> Send(StreamWriter writer, string input)
    {
        try
        {
            await using (writer)
            {
                await writer.WriteAsync(input);
            }

            return "";
        }
        catch (IOException failure)
        {
            return failure.Message;
        }
    }
}
