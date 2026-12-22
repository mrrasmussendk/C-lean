using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Parse;

namespace Gate.Collect;

/// <summary>One run of the test command. A mutant ID switches that mutant on; Built says an earlier run built the checkout.</summary>
internal sealed record TestCall(Selection Tests, double Limit)
{
    public string Mutant { get; init; } = "";

    /// <summary>A file the switched code appends the IDs of the mutants it reaches to.</summary>
    public string Reached { get; init; } = "";

    public string Built { get; init; } = "";
}

internal sealed record TestOutcome(int ExitCode, string Junit, string Error, IReadOnlyList<TestRun> Tests);

/// <summary>Runs a single suite or mutant command with its own report and selection.</summary>
internal static class TestRunner
{
    public static MutantResult Result(MutantPlan plan, TestOutcome outcome)
    {
        var tests = outcome.Tests;
        var killers = tests.Where(test => test.Failed).Select(test => test.Name).ToList();
        return new MutantResult(plan, outcome.ExitCode == Processes.TimedOut ? Mutation.Timeout : Mutation.Status(tests), killers);
    }

    /// <summary>A failed command can leave a partial report. It provides no evidence of a test failure.</summary>
    private static IReadOnlyList<TestRun> Readable(string junit)
    {
        try
        {
            return InterchangeText.Tests(junit);
        }
        catch (System.Xml.XmlException)
        {
            return [];
        }
    }

    public static TestOutcome Run(Turn turn, TestCall call)
    {
        var junit = Surroundings.TemporaryDirectory() + ".xml";
        var variables = new Dictionary<string, string>
        {
            ["GATE_JUNIT"] = junit,
            ["GATE_TEST_FILES"] = string.Join(' ', call.Tests.Files),
            ["GATE_TESTS"] = string.Join('|', call.Tests.Names),
            ["GATE_TEST_SELECTION_REASON"] = call.Tests.Reason,
            ["GATE_MUTANT"] = call.Mutant,
            ["GATE_MUTANT_REACHED"] = call.Reached,
            ["GATE_MUTANT_FILES"] = call.Reached.Length > 0 ? turn.HitFile : "",
            ["GATE_TRACE"] = call.Mutant.Length == 0 ? "1" : "0",
            ["GATE_BUILT"] = call.Built,
            ["PYTHONDONTWRITEBYTECODE"] = "1",
        };
        var result = Processes.Run(new ProcessCall("sh", ["-c", turn.Command], turn.Bench.Tree) { Variables = variables, TimeoutSeconds = call.Limit });
        var text = Files.Read(junit);
        Files.Remove(junit);
        return new TestOutcome(result.ExitCode, text, result.Error + result.Output, Readable(text));
    }
}
