using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Cli;

/// <summary>
/// A change to examine. `Home` is the repository whose checkouts and stored results are used; it differs from `Root`
/// only for a check that runs ahead on a copy of the commit.
/// </summary>
internal sealed record Examination(string Root, string Home, string MergeBase, Config Config)
{
    public ChangeSet Change { get; init; } = new([], []);

    /// <summary>Whether a change that is blocked already may skip its mutants.</summary>
    public bool StopEarly { get; init; }

    /// <summary>Whether results of an earlier run on the same code may be used.</summary>
    public bool Reuse { get; init; } = true;

    public string BaseOut => Path.Combine(Root, Layout.BaseOut);

    public string HeadOut => Path.Combine(Root, Layout.HeadOut);
}

/// <summary>The checkouts of both revisions, and the rules that stopped the check before its mutants ran.</summary>
internal sealed record CheckedOut((string Base, string Head) Trees, IReadOnlyList<string> Blocked);

/// <summary>Analyzes both revisions of a change and runs their tests, or takes the results of an earlier run on the same code.</summary>
internal static class RevisionCheck
{
    public static CheckedOut Run(Examination work)
    {
        var config = work.Config;
        var trees = (Base: BaseTree(work), Head: GitChange.Tree(work.Home, "head", GitChange.Commit(work.Root, "HEAD")));
        var key = EvidenceStore.BaseKey(work.Root, config, work.MergeBase);
        var before = Before(work, trees.Base, key);
        RegressionRun.Forget(work.Root, config);
        NativeRunner.AnalyzeHead(work.Root, config);
        before.Analysis.GetAwaiter().GetResult();
        if (config.Tests.Commands.Count == 0)
        {
            before.Suite.GetAwaiter().GetResult();
            return new CheckedOut(trees, []);
        }

        var headKey = new EvidenceStore(work.Home).HeadKey(work.Root, config, GitChange.Commit(work.Root, "HEAD"), key);
        var blocked = Tested(work, trees, before.Suite, headKey);
        before.Suite.GetAwaiter().GetResult();
        return new CheckedOut(trees, blocked);
    }

    /// <summary>Makes the results of the base ready before there is a change to check.</summary>
    public static void Prepare(Examination work)
    {
        var key = EvidenceStore.BaseKey(work.Root, work.Config, work.MergeBase);
        if (!new EvidenceStore(work.Home).Has(key))
        {
            Before(work, BaseTree(work), key).Suite.GetAwaiter().GetResult();
        }
    }

    private static string BaseTree(Examination work) => GitChange.Tree(work.Home, "base", work.MergeBase);

    /// <summary>The base is analyzed and its suite run while the head is being worked on.</summary>
    private static (Task Analysis, Task Suite) Before(Examination work, string tree, string key)
    {
        var store = new EvidenceStore(work.Home);
        if (work.Reuse && store.Restore(key, work.Config, work.BaseOut))
        {
            return (Task.CompletedTask, Task.CompletedTask);
        }

        var analysis = Task.Run(() => NativeRunner.AnalyzeBase(work.Root, work.Config, tree));
        return (analysis, Measured());

        async Task Measured()
        {
            await analysis;
            TestBench.Measure(new Bench(work.Root, tree, work.BaseOut), work.Config);
            store.Save(key, work.Config, work.BaseOut);
        }
    }

    /// <summary>The tests, the traces and the mutants of the head. Answers the rules that block already, for which no mutant was run.</summary>
    private static IReadOnlyList<string> Tested(Examination work, (string Base, string Head) trees, Task before, string key)
    {
        var store = new EvidenceStore(work.Home);
        var known = work.Reuse && store.Restore(key, work.Config, work.HeadOut);
        var blocked = !known && work.StopEarly ? BlockedBy(work, trees) : [];
        var bench = new Bench(work.Root, trees.Head, work.HeadOut);
        if (blocked.Count > 0)
        {
            Surroundings.PrintError($"c-lean: {string.Join(", ", blocked)} already blocks the change; its mutants are not run ({CheckCommand.KeepGoing} runs them)");
            TestBench.RunBlocked(bench, work.Config);
            return blocked;
        }

        if (known)
        {
            Surroundings.PrintError($"c-lean: the same code was tested before; its results are used again ({CheckCommand.Fresh} runs the tests)");
        }
        else
        {
            TestBench.RunHead(bench, work.Config, Scope(work) with { Settling = language => Settled(work, before, language) });
        }

        before.GetAwaiter().GetResult();
        if (Regression(work, trees) || !known)
        {
            store.Save(key, work.Config, work.HeadOut);
        }

        return blocked;
    }

    /// <summary>
    /// Runs the head's tests on the base when the change is a fix. The record that says so is not part of the key, so
    /// results from before it was written lack this run, and those from before it was taken back have one too many.
    /// </summary>
    private static bool Regression(Examination work, (string Base, string Head) trees)
    {
        if (!RegressionTests.Wanted(work.Config, InputReader.Records(work.Root, work.Change, trees), work.Change))
        {
            RegressionRun.Forget(work.Root, work.Config);
            return false;
        }

        if (RegressionRun.Done(work.Root, work.Config))
        {
            return false;
        }

        var bench = new Bench(work.Root, trees.Base, work.BaseOut);
        TestBench.Prepare(bench, work.Config);
        RegressionRun.Run(bench, trees.Head, work.Config, RegressionTests.Edited(work.Config, work.Change));
        return true;
    }

    private static MutationScope Scope(Examination work) =>
        new(work.Change.Lines, SnapshotReader.Read(work.HeadOut, work.Config.Languages))
        {
            Moves = work.Change.Lines.Any(line => line.Start == 1) ? GitChange.Moves(work.Root, work.MergeBase) : [],
        };

    /// <summary>The rules that stop the merge whatever the tests say. No baseline or acknowledgement excuses them.</summary>
    private static IReadOnlyList<string> BlockedBy(Examination work, (string Base, string Head) trees)
    {
        var read = InputReader.Read(work.Root, work.Change, trees, work.Config);
        var input = read with { ProjectPaths = ProjectFiles.Inventory(work.Root, work.Config, read.Architecture, "HEAD") };
        return C6Hardening.Weighed(input.Protected, Settings.Enforced(work.Config, Stages.BeforeTests(input)))
            .Where(C6Hardening.Stops).Select(finding => finding.Rule).Distinct().ToList();
    }

    /// <summary>Which tests the base already had is known only once its suite has run.</summary>
    private static Settling Settled(Examination work, Task before, string language)
    {
        before.GetAwaiter().GetResult();
        return Settling.From(work.Config, Documents.Read(Path.Combine(work.BaseOut, language, "tests.xml"), InterchangeText.Tests), InputReader.Protected(work.Root).MutationIgnore);
    }
}
