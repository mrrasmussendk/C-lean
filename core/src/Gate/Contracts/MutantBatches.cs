// C4 Test admission, the mutation run: stop testing a mutant as soon as no further test can change the decision.
using System.Collections.Concurrent;
using Gate.Model;

namespace Gate.Contracts;

/// <summary>
/// What settles a mutant. C4 asks two things of the kill matrix: does any test kill the mutant, and which new tests
/// make kills that neither an old test nor another new test makes. A kill by a test the base already had answers both
/// for this mutant. So does a kill by new tests alone, once each new test that could still gain from it is known to be
/// the only killer of some other mutant: no other test can then make all of its kills.
/// </summary>
internal sealed class Settling(IReadOnlySet<string> existing, bool anyKill, Func<MutantPlan, bool> counts)
{
    private readonly ConcurrentDictionary<string, bool> needed = new();

    /// <summary>Unless `tests.redundancy` can stop the change, nobody asks who else kills the mutant, so any kill settles it.</summary>
    public static Settling From(Config config, IReadOnlyList<TestRun> before, IReadOnlyList<MutantPattern> ignored) =>
        new(before.Select(test => test.Name).ToHashSet(), !config.Tests.AdmitsOnUniqueKill,
            plan => !C4TestAdmission.Ignored(ignored, plan));

    /// <summary>Whether running the remaining tests can change no finding.</summary>
    public bool By(IReadOnlyList<string> killers, IEnumerable<TestRun> remaining) =>
        killers.Count > 0
        && (anyKill || killers.Any(existing.Contains)
            || (killers.All(needed.ContainsKey) && remaining.All(test => existing.Contains(test.Name) || needed.ContainsKey(test.Name))));

    /// <summary>Remembers the new test that alone kills a mutant which C4 counts. Only every test of the selection can show that.</summary>
    public void Complete(MutantPlan plan, IReadOnlyList<string> killers)
    {
        if (counts(plan) && killers.Count == 1 && !existing.Contains(killers[0]))
        {
            needed[killers[0]] = true;
        }
    }
}

/// <summary>Splits an isolated selection into runs of whole test files. Their order comes from the selection.</summary>
internal static class MutantBatches
{
    private const int Growth = 2;

    /// <summary>Each batch is twice the one before: a kill is found early, and a survivor still needs few commands.</summary>
    public static IReadOnlyList<Selection> Split(Selection tests, int first)
    {
        if (tests.PerFile.Count == 0 || tests.PerFile.Count != tests.Files.Count)
        {
            return [tests];
        }

        var batches = new List<Selection>();
        var start = 0;
        for (var size = Math.Max(1, first); start < tests.Files.Count; size *= Growth)
        {
            batches.Add(Part(tests, start, size));
            start += size;
        }

        return batches;
    }

    private static Selection Part(Selection tests, int start, int size)
    {
        var perFile = tests.PerFile.Skip(start).Take(size).ToList();
        return tests with
        {
            Files = tests.Files.Skip(start).Take(size).ToList(),
            PerFile = perFile,
            Expected = perFile.SelectMany(file => file).ToList(),
        };
    }
}
