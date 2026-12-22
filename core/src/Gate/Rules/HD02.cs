// HD02: A change by the implementer must not touch a protected path
using Gate.Model;

namespace Gate.Rules;

internal static class HD02
{
    public static IReadOnlyList<Finding> Check(CheckInput input)
    {
        var config = input.Config;
        var touched = input.Change.Commits
            .Where(config.Implements)
            .SelectMany(commit => commit.Paths.Select(path => (commit, path)));
        return touched
            .Where(touch => Glob.MatchesAny(config.Protected, touch.path) && !Proposed(input, touch.path))
            .Select(touch => Finding(touch.commit, config.Implementer(touch.commit), touch.path))
            .ToList();
    }

    /// <summary>
    /// The implementer may write its own new change record. Existing and deleted records stay protected.
    /// </summary>
    private static bool Proposed(CheckInput input, string path) =>
        input.Records.Any(record => record.Path == path && !record.ExistsAtBase);

    private static Finding Finding(Commit commit, string implementer, string path)
    {
        var message = $"HD02: commit {commit.Id} by implementer '{implementer}' changes {path}, which `protected` in gate.yaml reserves for humans. Revert that file in the change. If the task cannot be done without it, run `c-lean conflict`.";
        return new Finding("HD02", Severities.Block, new Location(path, 0), message)
        {
            Fingerprint = $"HD02|{path}|{commit.Id}",
        };
    }
}
