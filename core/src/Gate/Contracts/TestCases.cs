// C4 Test admission: the cases of a parametrised test are rows of one test.
using System.Text.RegularExpressions;
using Gate.Model;

namespace Gate.Contracts;

internal static class TestCases
{
    /// <summary>`tests.test_a.test_b[1-2]` and `Ns.Tests.Adds(a: 1)`. A title with a space in it is prose, not a name.</summary>
    private static readonly Regex Case = new(@"^([^\s\[\(]+)[\[\(]", RegexOptions.Compiled);

    public static string Function(string test) => Case.Match(test) is { Success: true } match ? match.Groups[1].Value : test;

    /// <summary>
    /// The mutant with the functions of the given tests as its killers. A row costs one line and states one boundary,
    /// and a few sampled mutants cannot say which rows matter, so the rows stand or fall together.
    /// </summary>
    public static Mutant ByFunction(Mutant mutant, IReadOnlySet<string> tests) =>
        mutant with { KilledBy = mutant.KilledBy.Where(tests.Contains).Select(Function).Distinct().ToList() };
}
