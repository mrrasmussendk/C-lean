using Gate.Contracts;
using Gate.Effects;
using Gate.Model;

namespace Gate.Collect;

/// <summary>Tests one compiled-in mutant: batch after batch of test files, until the outcome is settled.</summary>
internal sealed record SwitchedRun(Turn Turn, IReadOnlySet<string> Reached, Settling? Settling)
{
    private const string AlreadyBuilt = "1";

    public (SelectedMutant Item, MutantResult Result) Execute(MutationJob job, IReadOnlyList<TestRun> suite)
    {
        var item = job.Item;
        var known = Known(item.Plan);
        if (known is not null)
        {
            return (item, known);
        }

        if (item.Tests.Expected.Count > 0)
        {
            if (Isolated(job) is { } settled)
            {
                return (item, settled);
            }

            item = item with { Tests = TestSelection.Everything with { Reason = "isolated run did not report the expected tests" } };
        }

        return (item, TestRunner.Result(item.Plan, Run(item.Plan, item.Tests, suite)));
    }

    /// <summary>The outcome of the selected files, or null when a run did not report the tests it should have.</summary>
    private MutantResult? Isolated(MutationJob job)
    {
        var plan = job.Item.Plan;
        var killers = new List<string>();
        var left = job.Item.Tests.Expected.Count;
        foreach (var batch in Settling is null ? [job.Item.Tests] : MutantBatches.Split(job.Item.Tests, job.Slots))
        {
            var outcome = Run(plan, batch, batch.Expected);
            if (outcome.ExitCode == Processes.TimedOut)
            {
                return TestRunner.Result(plan, outcome);
            }

            if (!IsolatedTests.SameTests(batch.Expected, outcome.Tests))
            {
                return null;
            }

            killers.AddRange(TestRunner.Result(plan, outcome).KilledBy);
            left -= batch.Expected.Count;
            if (left > 0 && Settling is not null && Settling.By(killers, job.Item.Tests.Expected.TakeLast(left)))
            {
                return new MutantResult(plan, Mutation.Killed, killers);
            }
        }

        Settling?.Complete(plan, killers);

        return new MutantResult(plan, killers.Count > 0 ? Mutation.Killed : Mutation.Survived, killers);
    }

    /// <summary>A mutant that hangs is stopped relative to the tests it runs, not to the size of the whole suite.</summary>
    private TestOutcome Run(MutantPlan plan, Selection tests, IReadOnlyList<TestRun> timed) =>
        TestRunner.Run(Turn, new TestCall(tests, Mutation.Limit(timed)) { Mutant = plan.Id, Built = AlreadyBuilt });

    /// <summary>The outcome of a mutant that needs no run: the package backed it out, or no test reaches it.</summary>
    private MutantResult? Known(MutantPlan plan) =>
        plan.Status.Length > 0 ? new MutantResult(plan, plan.Status, [])
        : Reached.Count > 0 && !Reached.Contains(plan.Id) ? new MutantResult(plan, Mutation.NoCoverage, [])
        : null;
}
