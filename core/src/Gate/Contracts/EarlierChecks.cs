// The checks of earlier changes. What worked before a change has to work after it, unless the change's record says otherwise.
using Gate.Model;

namespace Gate.Contracts;

internal static class EarlierChecks
{
    /// <summary>The checks the other records agreed on, named `change/check`, without those that some record replaces.</summary>
    public static IReadOnlyList<AcceptanceCriterion> Standing(ChangeRecord record, IReadOnlyList<ChangeRecord> records)
    {
        var others = Others(record, records);
        var replaced = others.Append(record).SelectMany(each => each.Replaces).Select(each => each.Check).ToHashSet();
        return others.SelectMany(Named).Where(check => !replaced.Contains(check.Id)).ToList();
    }

    /// <summary>What a record says it replaces although no earlier change checks it: most likely a name that is misspelt.</summary>
    public static IReadOnlyList<string> Unknown(ChangeRecord record, IReadOnlyList<ChangeRecord> records)
    {
        var known = Others(record, records).SelectMany(Named).Select(check => check.Id).ToHashSet();
        return record.Replaces.Where(replaced => !known.Contains(replaced.Check))
            .Select(replaced => $"`replaces` names '{replaced.Check}', which no earlier change checks. Write it as <change id>/<check id>.").ToList();
    }

    /// <summary>
    /// The checks that passed before the work. One that failed then says nothing about this change: its own change
    /// may not be done yet, or something else broke it.
    /// </summary>
    public static IReadOnlyList<AcceptanceCriterion> Holding(IReadOnlyList<AcceptanceCriterion> standing, IReadOnlyDictionary<string, int> before) =>
        standing.Where(check => before.TryGetValue(check.Id, out var exitCode) && exitCode == 0).ToList();

    private static IReadOnlyList<ChangeRecord> Others(ChangeRecord record, IReadOnlyList<ChangeRecord> records) =>
        records.Where(other => Name(other) != Name(record)).ToList();

    private static IEnumerable<AcceptanceCriterion> Named(ChangeRecord record) =>
        record.Acceptance.Where(check => check.IsTest).Select(check => check with { Id = $"{Name(record)}/{check.Id}", PassesBefore = true });

    /// <summary>The name of the file: two records cannot share it, whatever their `id` says.</summary>
    private static string Name(ChangeRecord record) => Path.GetFileNameWithoutExtension(record.Path);
}
