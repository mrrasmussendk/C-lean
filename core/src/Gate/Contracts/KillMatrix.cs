// C4 Test admission: which tests repeat what another test already shows.
using Gate.Model;

namespace Gate.Contracts;

/// <summary>
/// The mutants each test kills. A mutant is known by its place in the list: two mutants of one operator on one line
/// are two faults, and a test that kills one of them does not repeat a test that kills the other.
/// </summary>
internal sealed class KillMatrix
{
    private readonly IReadOnlyDictionary<string, HashSet<int>> kills;

    public KillMatrix(IReadOnlyList<Mutant> mutants, IReadOnlyList<string> tests)
    {
        var found = tests.Distinct().ToDictionary(test => test, _ => new HashSet<int>());
        foreach (var (mutant, index) in mutants.Select((mutant, index) => (mutant, index)))
        {
            foreach (var killer in mutant.KilledBy.Where(found.ContainsKey))
            {
                found[killer].Add(index);
            }
        }

        kills = found;
    }

    public bool KillsNothing(string test) => kills[test].Count == 0;

    public int Kills(string test) => kills[test].Count;

    /// <summary>
    /// A test worth keeping that makes every kill of this one, or empty. Of tests with the same kills the first by
    /// name is kept, so a group of equal tests never loses all of its members. The size of a kill set must not decide
    /// which test is named: a check that stops early does not know every kill of a test it keeps.
    /// </summary>
    public string CoveredBy(string test) =>
        KillsNothing(test) ? ""
        : kills.Keys.Where(other => Covers(other, test) && !kills.Keys.Any(third => Covers(third, other)))
            .Order(StringComparer.Ordinal).FirstOrDefault("");

    private bool Covers(string other, string test)
    {
        var larger = kills[other].Count > kills[test].Count;
        var tieBreak = kills[other].Count == kills[test].Count && string.CompareOrdinal(other, test) < 0;
        return other != test && (larger || tieBreak) && kills[test].IsSubsetOf(kills[other]);
    }
}
