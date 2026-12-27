// C4 Test admission: a test is admitted on what it adds, not on its existence.
using Gate.Model;

namespace Gate.Contracts;

internal static class C4TestAdmission
{
    private const string Survived = "Survived";
    private const string Uncovered = Mutation.NoCoverage;
    private const int ReplacementLength = 60;

    /// <summary>Two different tests often share one or two sampled kills. Fewer than this many say nothing about them.</summary>
    private const int SharedKills = 3;

    public static IReadOnlyList<Finding> Check(CheckInput input)
    {
        var head = input.Revisions.Head;
        if (input.BlockedBefore.Count > 0)
        {
            return [.. Failing(head), .. PropertyTests.Missing(input), Deferred(input.BlockedBefore)];
        }

        if (!head.HasMutationReport)
        {
            return [MissingReport(input.Config)];
        }

        var mutants = ChangedMutants(input);
        return [.. Failing(head), .. Survivors(input, mutants), .. Redundant(input, mutants), .. RegressionTests.Missing(input), .. PropertyTests.Missing(input)];
    }

    /// <summary>Tests that kill nothing, or whose kills another test also makes (nightly pruning).</summary>
    public static IReadOnlyList<string> PruneCandidates(IReadOnlyList<Mutant> matrix, IReadOnlyList<string> tests)
    {
        var kills = new KillMatrix(matrix, tests);
        return tests.Where(test => kills.KillsNothing(test) || kills.CoveredBy(test).Length > 0).ToList();
    }

    private static IEnumerable<Finding> Failing(Snapshot head) =>
        head.Tests.Where(test => test.Failed)
            .Select(test => Blocking.At("C4.failing", new Location(test.Name, 0), $"test {test.Name} fails on the head of the change, before any mutant is applied. Make it pass; no test is admitted while the suite is red."));

    /// <summary>Not a pass: the findings it names block the change, and the next check without them runs the mutants.</summary>
    private static Finding Deferred(IReadOnlyList<string> rules) =>
        new("C4.deferred", Severities.Report, new Location(".gate/out", 0), $"C4.deferred: the mutants of the changed lines and the traced suite were not run, because {string.Join(", ", rules)} already blocks the change. Fix that first, or pass --keep-going to see every finding now.")
        {
            Fingerprint = "C4.deferred",
        };

    private static Finding MissingReport(Config config) =>
        new("C4.report", Severities.Named(config.Tests.MissingReport.Length > 0 ? config.Tests.MissingReport : Severities.Block.Name), new Location(".gate/out", 0), "C4.report: there is no .gate/out/<language>/mutation.json for any language in gate.yaml, so no test can be admitted. Set `tests.commands.<language>` in gate.yaml to the project's test command (it must write JUnit XML to $GATE_JUNIT); `c-lean check` then runs the suite once per mutant of the changed lines itself.")
        {
            Fingerprint = "C4.report",
        };

    private static IReadOnlyList<Mutant> ChangedMutants(CheckInput input)
    {
        var lines = input.Change.Lines;
        var ignored = input.Protected.MutationIgnore;
        return input.Revisions.Head.Mutants
            .Where(mutant => lines.Any(range => range.Path == mutant.File && range.Start <= mutant.Line && mutant.Line <= range.End))
            .Where(mutant => !Matches(ignored, mutant))
            .ToList();
    }

    private static IEnumerable<Finding> Survivors(CheckInput input, IReadOnlyList<Mutant> mutants)
    {
        var waivers = input.Protected.Waivers;
        var nearby = new NearbyTests(input.Revisions.Head);
        var survivors = mutants
            .Where(mutant => mutant.Status == Survived && !Matches(waivers, mutant))
            .Select(mutant => Blocking.At("C4.survivor", new Location(mutant.File, mutant.Line), $"mutant {Described(mutant)} on changed line {mutant.Line} of {mutant.File} is covered by tests and none of them fails for it. {nearby.Advice(mutant)}. If the code behaves the same with it for every input, leave the code as it is and tell a human why; they can run `c-lean tests waive '{mutant.Id}' --because \"<why>\"`."));
        var severity = Severities.Named(input.Config.Tests.Uncovered);
        var uncovered = mutants
            .Where(mutant => mutant.Status == Uncovered && !Matches(waivers, mutant))
            .GroupBy(mutant => new Location(mutant.File, mutant.Line))
            .Select(line => Unreached(line.Key, [.. line], Extent(line.Key, mutants)) with { Severity = severity });
        return survivors.Concat(uncovered);
    }

    private static string Described(Mutant mutant) =>
        mutant.Replacement.Length > 0 ? $"{mutant.Mutator} (the code becomes `{OneLine(mutant.Replacement)}`)" : mutant.Mutator;

    /// <summary>A replacement can be a whole block, and a message is one line.</summary>
    private static string OneLine(string code)
    {
        var line = string.Join(' ', code.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > ReplacementLength ? line[..ReplacementLength] + "…" : line;
    }

    /// <summary>One finding per line: one test that reaches it answers for every mutant on it.</summary>
    private static Finding Unreached(Location line, IReadOnlyList<Mutant> mutants, string extent) =>
        new("C4.uncovered", Severities.Block, line, $"C4.uncovered: no test reaches {extent} changed line {line.Line} of {line.File}, so nothing shows that it works. Add a test that runs it and asserts on the result, or delete the line if nothing needs it. If no test can reach it, tell a human why; they can run {string.Join(" and ", mutants.Select(mutant => $"`c-lean tests waive '{mutant.Id}' --because \"<why>\"`"))}.")
        {
            Fingerprint = $"C4.uncovered|{line.File}:{line.Line}",
        };

    /// <summary>A test may run `a or b * 2` and never get to `b * 2`.</summary>
    private static string Extent(Location line, IReadOnlyList<Mutant> mutants) =>
        mutants.Any(mutant => mutant.File == line.File && mutant.Line == line.Line && mutant.Status != Uncovered) ? "a part of" : "any of";

    /// <summary>New tests are held against the tests of the base first, and then against each other.</summary>
    private static IEnumerable<Finding> Redundant(CheckInput input, IReadOnlyList<Mutant> mutants)
    {
        if (!input.Config.Tests.AdmitsOnUniqueKill)
        {
            return [];
        }

        var existing = input.Revisions.Base.Tests.Select(test => test.Name).ToHashSet();
        var added = input.Revisions.Head.Tests.Select(test => test.Name).Where(name => !existing.Contains(name)).ToHashSet();
        var functions = added.Select(TestCases.Function).Distinct().ToList();
        var unique = mutants.Where(mutant => !mutant.KilledBy.Any(existing.Contains)).Select(mutant => TestCases.ByFunction(mutant, added)).ToList();
        var kills = new KillMatrix(unique, functions);
        var proving = RegressionTests.Proving(input);
        return from test in functions
               where !proving.Contains(test)
               let other = kills.Kills(test) < SharedKills ? "" : kills.CoveredBy(test)
               where kills.KillsNothing(test) || other.Length > 0
               let evidence = other.Length > 0 ? $"makes no kill that new test {other} does not also make" : "adds no unique kill"
               select new Finding("C4.redundant", Severities.Named(input.Config.Tests.Redundancy), new Location(test, 0), $"new test {test} {evidence} among {mutants.Count} changed-line mutants. This sampled evidence does not establish redundancy; review its specification, regression and property coverage before removing it.")
               {
                   Fingerprint = $"C4.redundant|{test}",
               };
    }

    /// <summary>Whether the ignore list keeps the mutant out of every decision.</summary>
    public static bool Ignored(IReadOnlyList<MutantPattern> patterns, MutantPlan plan) =>
        Matches(patterns, new Mutant(plan.File, plan.Line, plan.Mutator, plan.Status) { KilledBy = [], Context = plan.Context });

    private static bool Matches(IReadOnlyList<MutantPattern> patterns, Mutant mutant) =>
        patterns.Any(pattern => Glob.Matches(pattern.Path, mutant.File)
            && (pattern.Mutator == "*" || pattern.Mutator == mutant.Mutator)
            && (pattern.Code.Length == 0 || pattern.Code == mutant.Code)
            && (pattern.Replacement.Length == 0 || pattern.Replacement == mutant.Replacement)
            && (pattern.Context.Length == 0 || pattern.Context == mutant.Context));
}
