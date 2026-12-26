using Gate.Effects;

namespace Gate.Collect;

/// <summary>
/// The right to use the gate's checkouts of one repository. One check has it at a time. A check that somebody waits for
/// stops one that runs ahead for another commit, and waits for one that runs ahead for the same commit: its results are
/// about to be stored. The operating system gives the lock back when a check ends, however it ends.
/// </summary>
internal sealed class CheckClaim : IDisposable
{
    private const string HolderFile = "check.holder";
    private const string Ahead = "ahead";

    private readonly IDisposable held;
    private readonly string holder;

    private CheckClaim(IDisposable held, string holder)
    {
        this.held = held;
        this.holder = holder;
    }

    /// <summary>For a check that somebody waits for.</summary>
    public static CheckClaim Wait(string home, string commit)
    {
        var said = false;
        while (true)
        {
            if (Try(home, commit, "") is { } claim)
            {
                return claim;
            }

            Overtake(home, commit);
            if (!said)
            {
                Surroundings.PrintError("c-lean: waiting for the check that is already running here");
                said = true;
            }

            Surroundings.Pause();
        }
    }

    /// <summary>For a check that runs ahead. Null when the commit is no longer the one worked on, or is being checked already.</summary>
    public static CheckClaim? RunAhead(string home, string commit)
    {
        while (GitChange.Commit(home, "HEAD") == commit)
        {
            if (Try(home, commit, Ahead) is { } claim)
            {
                return claim;
            }

            if (Holder(home) is { IsAhead: true } other && other.Commit == commit)
            {
                return null;
            }

            Overtake(home, commit);
            Surroundings.Pause();
        }

        return null;
    }

    public void Dispose()
    {
        Files.Write(holder, "");
        held.Dispose();
    }

    private static CheckClaim? Try(string home, string commit, string kind)
    {
        if (!Files.TryLock(Surroundings.TreeDirectory(home, "check.lock"), out var held))
        {
            return null;
        }

        var path = Surroundings.TreeDirectory(home, HolderFile);
        Files.Write(path, $"{Processes.Own()}\n{kind}\n{commit}");
        GitChange.Unlock(home);
        return new CheckClaim(held, path);
    }

    private static void Overtake(string home, string commit)
    {
        if (Holder(home) is { IsAhead: true } other && other.Commit != commit)
        {
            Processes.Stop(other.Process);
        }
    }

    private sealed record HeldBy(string Process, bool IsAhead, string Commit);

    private static HeldBy? Holder(string home) =>
        Files.Read(Surroundings.TreeDirectory(home, HolderFile)).Split('\n') is [var process, var kind, var commit] ? new HeldBy(process, kind == Ahead, commit) : null;
}
