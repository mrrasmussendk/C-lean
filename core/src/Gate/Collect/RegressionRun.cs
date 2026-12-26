using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>Runs the head's tests against the production code of the base, for a change that is recorded as a fix.</summary>
internal static class RegressionRun
{
    /// <summary>The marker of a run whose command reported no test at all, such as one that did not compile.</summary>
    private const string NoTests = "<testsuites/>";

    /// <summary>
    /// The base checkout gets the test files of the head and is put back afterwards, because later stages read it.
    /// A command that hangs or reports nothing is recorded as a run without tests: it is no evidence either way.
    /// </summary>
    public static void Run(Bench before, string headTree, Config config, IReadOnlyList<string> tests)
    {
        try
        {
            foreach (var path in tests)
            {
                Overlay(Path.Combine(headTree, path), Path.Combine(before.Tree, path));
            }

            foreach (var (language, command) in config.Tests.Commands)
            {
                var output = Path.Combine(before.Root, Layout.HeadOut, language);
                var suite = Documents.Read(Path.Combine(output, "tests.xml"), InterchangeText.Tests);
                var turn = new Turn(before, language, command, new MutationScope([], TestBench.Empty));
                var outcome = TestRunner.Run(turn, new TestCall(TestSelection.Everything, Mutation.Limit(suite)));
                Files.Write(Path.Combine(output, Layout.Regression), outcome.Tests.Count > 0 ? outcome.Junit : NoTests);
            }
        }
        finally
        {
            GitChange.Restore(before.Tree);
        }
    }

    public static bool Done(string root, Config config) =>
        config.Tests.Commands.Keys.All(language => Files.Exists(Path.Combine(root, Layout.HeadOut, language, Layout.Regression)));

    /// <summary>The result of an earlier check must not be taken for this change's.</summary>
    public static void Forget(string root, Config config)
    {
        foreach (var language in config.Languages)
        {
            var path = Path.Combine(root, Layout.HeadOut, language, Layout.Regression);
            if (Files.Exists(path))
            {
                Files.Remove(path);
            }
        }
    }

    private static void Overlay(string from, string to)
    {
        if (Files.Exists(from))
        {
            Files.Copy(from, to);
        }
        else if (Files.Exists(to))
        {
            Files.Remove(to);
        }
    }
}
