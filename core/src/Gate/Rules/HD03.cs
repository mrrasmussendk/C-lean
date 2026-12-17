// HD03: A change must not modify or delete existing tests unless its change record declares it
using Gate.Model;

namespace Gate.Rules;

internal static class HD03
{
    public static IReadOnlyList<Finding> Check(CheckInput input)
    {
        var revisions = input.Revisions;
        var head = revisions.Head.Units.Where(unit => unit.Test).GroupBy(unit => unit.Id).ToDictionary(group => group.Key, group => group.First().Hash);
        var declared = input.Records.SelectMany(record => record.DeclaredTests).ToHashSet();
        var deletions = input.Records.SelectMany(record => record.DeletedTests).ToHashSet();
        return revisions.Base.Units
            .Where(unit => unit.Test && head.GetValueOrDefault(unit.Id, "") != unit.Hash)
            .Select(unit => (unit, modified: head.ContainsKey(unit.Id)))
            .Where(change => !Declared(change.unit, change.modified ? declared : deletions))
            .Select(change => Finding(change.unit, change.modified ? "modified" : "deleted"))
            .ToList();
    }

    private static bool Declared(Unit test, IReadOnlySet<string> allowed) =>
        allowed.Contains(test.Id) || allowed.Contains(test.File);

    private static Finding Finding(Unit test, string what)
    {
        var message = $"HD03: existing test {test.Id} ({test.File}:{test.StartLine} at base) is {what} by this change without a matching declaration in the change record. Deletions require `tests.delete`. Restore the test, or have the change record declare it before implementation.";
        return new Finding("HD03", Severities.Block, new Location(test.File, test.StartLine), message)
        {
            Fingerprint = $"HD03|{test.File}|{test.Id}",
        };
    }
}
