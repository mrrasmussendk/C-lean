using Gate.Model;

namespace Gate.Contracts;

internal sealed record FileCoverage(IReadOnlyList<string> Reached, IReadOnlyList<SwitchHit> Hits,
    IReadOnlyList<TestRun> Plain, IReadOnlyList<TestRun> Traced)
{
    /// <summary>
    /// Also select the test files that import the mutant's module without having evaluated its switch. In a
    /// deterministic process they cannot kill it, and in a large project nearly every file imports a central module.
    /// The nightly run includes them, so that a suite which breaks that assumption shows up there.
    /// </summary>
    public bool WithImporters { get; init; }

    /// <summary>The test files the change itself touches. They were written for the changed lines, so they run first.</summary>
    public IReadOnlySet<string> Changed { get; init; } = new HashSet<string>();
}

/// <summary>Independent test processes can report the entry file for each switch evaluation.</summary>
internal static class IsolatedTests
{
    public static IReadOnlyList<SelectedMutant> Select(Graph graph, IReadOnlyList<SelectedMutant> plans, FileCoverage coverage)
    {
        if (coverage.Hits.Count == 0 || !Complete(coverage))
        {
            return plans;
        }

        var modules = graph.Nodes.Where(node => node.Kind == "module").ToList();
        var imports = graph.Edges.Where(edge => edge.Kind == "import").ToList();
        if (!ValidModules(modules, imports))
        {
            return plans;
        }

        var root = coverage.Hits[0].Root.Replace('\\', '/') + "/";
        var tests = coverage.Traced.ToLookup(test => Relative(root, test.File));
        var entries = modules.Where(module => module.Test).Select(module => module.File).ToHashSet();
        if (tests.Any(group => !entries.Contains(group.Key) || !Safe(group.Key)))
        {
            return plans;
        }

        var files = modules.ToDictionary(node => node.Id, node => node.File);
        var followed = coverage.WithImporters ? imports : [];
        var importers = followed.ToLookup(edge => files[edge.To], edge => files[edge.From]);
        var hits = coverage.Hits.ToLookup(hit => hit.Id, hit => (File: Relative(root, hit.File), hit.Differs));
        var sources = modules.Where(node => !node.Test).Select(node => node.File).ToHashSet();
        var affected = plans.Select(item => item.Plan.File).Distinct().Where(sources.Contains)
            .ToDictionary(file => file, file => TestSelection.Closure([file], importers));
        return plans.Select(item =>
        {
            var reached = hits[item.Plan.Id].ToList();
            var observed = reached.Where(hit => coverage.WithImporters || hit.Differs).Select(hit => hit.File).ToHashSet();
            return reached.Count == 0 || !reached.All(hit => tests.Contains(hit.File)) ? item
                : observed.Count == 0 ? Survivor(item)
                : Narrow(item, new(observed, coverage.Changed), affected.GetValueOrDefault(item.Plan.File), tests);
        }).ToList();
    }

    /// <summary>Every test behaves as it does without the mutant, and the suite passed, so there is nothing to run.</summary>
    private static SelectedMutant Survivor(SelectedMutant item) =>
        new(item.Plan with { Status = Mutation.Survived }, new Selection([], [])
        {
            Reason = "not run: no test evaluates the mutated expression to another value",
        });

    /// <summary>The files that reached the mutant, and those the change touches.</summary>
    private sealed record Likely(IReadOnlySet<string> Observed, IReadOnlySet<string> Changed);

    private static SelectedMutant Narrow(SelectedMutant item, Likely likely,
        IReadOnlySet<string>? affected, ILookup<string, TestRun> tests)
    {
        if (affected is null)
        {
            return item;
        }

        // Files that reached the mutant are the likeliest to kill it, first those of the change. Quick ones say so soonest.
        var files = tests.Where(group => affected.Contains(group.Key) || likely.Observed.Contains(group.Key))
            .OrderBy(group => likely.Observed.Contains(group.Key) ? 0 : 1)
            .ThenBy(group => likely.Changed.Contains(group.Key) ? 0 : 1)
            .ThenBy(group => group.Sum(test => test.Seconds))
            .ToList();
        return item with
        {
            Tests = new Selection(files.Select(group => group.Key).ToList(), [])
            {
                Reason = "isolated test files: observed switch hits" + (affected.Count > 1 ? " and transitive module importers" : ""),
                Expected = files.SelectMany(group => group).ToList(),
                PerFile = files.Select(group => (IReadOnlyList<TestRun>)group.ToList()).ToList(),
            },
        };
    }

    private static bool Complete(FileCoverage coverage) =>
        coverage.Hits[0].Root.Length > 0 && coverage.Hits.All(hit => hit.Root == coverage.Hits[0].Root)
        && coverage.Reached.Order().SequenceEqual(coverage.Hits.Select(hit => hit.Id).Order())
        && coverage.Plain.Select(test => test.Name).Distinct().Count() == coverage.Plain.Count
        && SameTests(coverage.Plain, coverage.Traced);

    public static bool SameTests(IReadOnlyList<TestRun> expected, IReadOnlyList<TestRun> actual) =>
        expected.Count == actual.Count && expected.Select(test => (test.File, test.Name)).ToHashSet()
            .SetEquals(actual.Select(test => (test.File, test.Name)));

    private static bool ValidModules(IReadOnlyList<Node> modules, IReadOnlyList<Edge> imports)
    {
        var ids = modules.Select(node => node.Id).ToHashSet();
        return !ids.Contains("") && ids.Count == modules.Count
            && modules.Select(node => node.File).Distinct().Count() == modules.Count
            && imports.All(edge => ids.Contains(edge.From) && ids.Contains(edge.To));
    }

    private static string Relative(string root, string file)
    {
        var path = file.Replace('\\', '/');
        return path.StartsWith(root, StringComparison.Ordinal) ? path[root.Length..] : "";
    }

    private static bool Safe(string file) =>
        file.Length > 0 && file[0] != '-' && file.Split('/').All(part => part is not ("" or "." or ".."))
        && file.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '-' or '_');
}
