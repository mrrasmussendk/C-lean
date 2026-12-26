using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>Asks git what the change did.</summary>
internal static class GitChange
{
    private const string CommitFormat =
        $"--format={GitText.CommitMark}%H{GitText.FieldMark}%an %ae{GitText.FieldMark}%(trailers:key=Co-authored-by,valueonly,unfold,separator=%x02)";

    public static string MergeBase(string root, string baseRef) =>
        Git(root, ["merge-base", baseRef, "HEAD"]).Trim();

    public static string Commit(string root, string revision) =>
        Git(root, ["rev-parse", "--verify", $"{revision}^{{commit}}"]).Trim();

    /// <summary>Whether the files are those of the last commit, apart from what git ignores.</summary>
    public static bool IsClean(string root) =>
        Git(root, ["status", "--porcelain", "-z"]).Length == 0;

    /// <summary>Every file of a commit with the hash of its content.</summary>
    public static string Listing(string root, string commit) =>
        Git(root, ["ls-tree", "-r", "-z", "--full-tree", commit]);

    /// <summary>A check that was stopped may have left git's own lock in a checkout. Whoever holds the claim may remove it.</summary>
    public static void Unlock(string home)
    {
        foreach (var tree in new[] { "base", "head", "ahead" }.Select(name => Surroundings.TreeDirectory(home, name)).Where(tree => Files.Exists(Path.Combine(tree, ".git"))))
        {
            var found = Processes.Run(new ProcessCall("git", ["rev-parse", "--git-path", "index.lock"], tree));
            if (found.ExitCode == 0)
            {
                Files.Remove(Path.Combine(tree, found.Output.Trim()));
            }
        }
    }

    public static ChangeSet Read(string root, string mergeBase)
    {
        var log = Git(root, [.. Plain, "log", "-z", "--reverse", "--no-renames", "-c", CommitFormat, "--name-only", $"{mergeBase}..HEAD"]);
        var diff = Git(root, [.. Plain, "diff", "--no-color", "--no-ext-diff", "--no-renames", "--src-prefix=a/", "--dst-prefix=b/", "-U0", mergeBase, "HEAD"]);
        return new ChangeSet(GitText.Commits(log), GitText.Lines(diff));
    }

    /// <summary>Only mutation planning may pair deletions with additions. Rules still see both paths and every new line.</summary>
    public static IReadOnlyList<FileMove> Moves(string root, string mergeBase) =>
        GitText.Moves(Git(root, [.. Plain, "diff", "--no-color", "--no-ext-diff", "--no-textconv", "--no-relative",
            "--src-prefix=a/", "--dst-prefix=b/", "-U0", "--raw", "--patch", "-z", "--no-abbrev",
            "--find-renames=90%", "--diff-filter=R", mergeBase, "HEAD"]));

    /// <summary>
    /// Settings that make git's output the same on every machine, whatever the user's configuration: paths are
    /// printed as they are, not quoted and escaped, and the log ends each path with a NUL (`-z`), so that a name
    /// with a quote, a tab or a backslash in it arrives unchanged. The history and rule diff disable rename detection, so a file that
    /// is moved shows under both its old and its new name; `-c` on the log, so a merge commit lists the paths it
    /// changed itself; and fixed prefixes without colour on the diff.
    /// </summary>
    private static readonly IReadOnlyList<string> Plain = ["-c", "core.quotepath=off"];

    /// <summary>
    /// A checkout of one revision in a directory kept between runs, reset to exactly that revision.
    /// Files git ignores (build outputs, restored packages) survive, so the next build is incremental.
    /// </summary>
    public static string Tree(string root, string name, string revision)
    {
        var tree = Surroundings.TreeDirectory(root, name);
        var commit = Commit(root, revision);
        Git(root, ["worktree", "prune"]);
        if (Files.Exists(Path.Combine(tree, ".git")) && Processes.Run(new ProcessCall("git", ["rev-parse", "--git-dir"], tree)).ExitCode != 0)
        {
            Files.RemoveDirectory(tree);
            Git(root, ["worktree", "prune"]);
        }

        if (Files.Exists(Path.Combine(tree, ".git")))
        {
            Git(tree, ["checkout", "--quiet", "--force", "--detach", commit]);
            Restore(tree);
            return tree;
        }

        Git(root, ["worktree", "add", "--force", "--detach", tree, commit]);
        return tree;
    }

    /// <summary>Puts a checkout of the gate's own back to the revision it is at. Files git ignores survive.</summary>
    public static void Restore(string tree)
    {
        Git(tree, ["reset", "--quiet", "--hard"]);
        Git(tree, ["clean", "--quiet", "-fd"]);
    }

    /// <summary>First-parent history of the trailing window, oldest first, with the paths each commit changed.</summary>
    public static IReadOnlyList<Commit> Window(string root, string mergeBase)
    {
        return GitText.Commits(Git(root, [.. Plain, "log", "-z", "--no-renames", "--first-parent", "-m", "--reverse", $"--since={WindowDays}.days", CommitFormat, "--name-only", mergeBase]));
    }

    private const int WindowDays = 90;

    /// <summary>
    /// The files under the root that differ from where the branch left its target, committed or not, however they were
    /// written. Without a known target branch, those that differ from HEAD. Deleted files are left out.
    /// </summary>
    public static IReadOnlyList<string> Touched(string root)
    {
        var start = Start(root);
        var changed = Git(root, ["diff", "--name-only", "--no-renames", "--diff-filter=d", "--relative", "-z", start]);
        var added = Git(root, ["ls-files", "--others", "--exclude-standard", "-z"]);
        return (changed + added).Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
    }

    /// <summary>Where the branch left its target, or HEAD when no target is known.</summary>
    public static string Start(string root) => LeftTarget(root).FirstOrDefault("HEAD");

    /// <summary>Every file of the working tree that git tracks or would add: what a commit of everything would hold.</summary>
    public static IReadOnlyList<string> Present(string root)
    {
        var deleted = Git(root, ["ls-files", "--deleted", "-z"]).Split('\0');
        return Git(root, ["ls-files", "--cached", "--others", "--exclude-standard", "-z"])
            .Split('\0', StringSplitOptions.RemoveEmptyEntries).Except(deleted).ToList();
    }

    /// <summary>Whether the branch's target already had the file. Without a known target nothing says so, and CI decides.</summary>
    public static bool OnTarget(string root, string path) =>
        LeftTarget(root).Any(start => Processes.Run(new ProcessCall("git", ["cat-file", "-e", $"{start}:./{path}"], root)).ExitCode == 0);

    /// <summary>The commit where the branch left its target, or nothing when no target is known.</summary>
    private static IReadOnlyList<string> LeftTarget(string root) =>
        Targets.Select(target => Processes.Run(new ProcessCall("git", ["merge-base", target, "HEAD"], root)))
            .Where(found => found.ExitCode == 0).Select(found => found.Output.Trim()).Take(1).ToList();

    private static readonly IReadOnlyList<string> Targets = ["origin/HEAD", "origin/main", "origin/master"];

    /// <summary>The branch being worked on, which names the change in the gate's log; empty outside a repository.</summary>
    public static string Branch(string root)
    {
        var result = Processes.Run(new ProcessCall("git", ["rev-parse", "--abbrev-ref", "HEAD"], root));
        return result.ExitCode == 0 ? result.Output.Trim() : "";
    }

    /// <summary>A file as the checkout's commit has it, whatever an adapter wrote over it.</summary>
    public static string Committed(string tree, string path) =>
        Git(tree, ["show", $"HEAD:./{path}"]);

    public static string UserName(string root) =>
        Git(root, ["config", "user.name"]).Trim();

    public static string Git(string root, IReadOnlyList<string> arguments)
    {
        var result = Processes.Run(new ProcessCall("git", arguments, root));
        return result.ExitCode == 0 ? result.Output : throw new GateFailure($"`git {string.Join(' ', arguments)}` in {root} failed with exit code {result.ExitCode}: {result.Error.Trim()}. The gate needs a git repository in which the base revision exists; pass --base <ref> or fetch it.");
    }
}
