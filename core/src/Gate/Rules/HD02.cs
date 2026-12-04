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
            .Select(touch => Finding(touch.commit, touch.path))
            .ToList();
    }

    /// <summary>
    /// The implementer may write the change record of its own change, as a proposal: C1 then requires that a
    /// human committed its approval last. A record the change deletes is not a proposal and stays protected.
    /// </summary>
    private static bool Proposed(CheckInput input, string path) =>
        input.Records.Any(record => record.Path == path);

    private static Finding Finding(Commit commit, string path)
    {
        var message = $"HD02: commit {commit.Id} by implementer '{commit.Author}' changes {path}, which `protected` in gate.yaml reserves for humans. Revert that file in the change. If the task cannot be done without it, run `c-lean conflict`.";
        return new Finding("HD02", Severities.Block, new Location(path, 0), message)
        {
            Fingerprint = $"HD02|{path}|{commit.Id}",
        };
    }
}
