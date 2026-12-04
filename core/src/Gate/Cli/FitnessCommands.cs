using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;
using Gate.Model;
using Gate.Rules;

namespace Gate.Cli;

/// <summary>`c-lean fitness`: measures the fitness functions of the repository now. `c-lean fitness new`: starts one, switched off.</summary>
internal static class FitnessCommands
{
    private const string Template = """
        # A fitness function of this repository: one number measured on the whole code, held to a limit.
        # One file per function; the file is named after its ID. `c-lean check` measures it on every
        # change, `c-lean fitness` measures it now, and `c-lean rules` lists it.
        id: {id}

        # One sentence: what must hold.
        definition: The number of TODO comments must not grow

        # block   the change cannot merge while the limit is broken
        # warn    a human must acknowledge it
        # report  recorded, never stops a change
        # off     not measured. A new function starts off: set one of the others when it is written.
        severity: off

        # The program that measures, in any language, run in the repository root. It exits 0 and prints
        # the measurement, a number, as the last line of its output. No shell reads this line, so a pipe
        # belongs in a script.
        command: tools/count-todos

        # What the number counts, for the report. Optional.
        unit: comments

        # The limit. Give at least one of the three.
        #   max      the measurement must not be above this
        #   min      the measurement must not be below this
        #   ratchet  down: the measurement must not be above what the base of the change measures;
        #            up: it must not be below that. The command is run in a checkout of the base too.
        ratchet: down
        # max: 40
        # min: 0

        # Measure only when the change touches one of these files. Without it: on every change.
        # files: ["src/**"]

        # Stop the command after this many seconds. Without it: 300.
        # timeout_seconds: 300

        # What to do when the limit is broken.
        fix: Do the work a TODO names, or file it where work is tracked and delete the comment.

        """;

    public static int Run(IReadOnlyList<string> arguments)
    {
        var root = Options.Value(arguments, Options.RootOption, Options.Here);
        var functions = FitnessFiles.Load(root);
        var findings = functions.Where(function => function.Severity != Severities.Off)
            .Select(function => Fitness.Judged(new FitnessEvidence(function, FitnessFiles.Measured(root, function))))
            .ToList();
        foreach (var line in Listed(functions, Guide.Pen()).Concat(Report.Lines(root, findings)))
        {
            Surroundings.Print(line);
        }

        Surroundings.Print(functions.Any(function => function.Ratchet.Length > 0) ? "A ratchet is judged by `c-lean check`, which also measures the base of the change." : "");
        return findings.Any(C6Hardening.Stops) ? C6Hardening.Blocked : C6Hardening.Passed;
    }

    public static int New(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        var id = words.Count > 0 ? words[0] : throw new GateFailure("the ID is missing. Usage: c-lean fitness new <ID>, as in c-lean fitness new BUNDLE-SIZE");
        var path = Path.Combine(Options.Value(arguments, Options.RootOption, Options.Here), Layout.Fitness, $"{id}.yaml");
        if (Files.Exists(path) || Files.Exists(Path.Combine(Options.Value(arguments, Options.RootOption, Options.Here), Layout.Rules, $"{id}.yaml")))
        {
            throw new GateFailure($"{path}: a rule or fitness function with this ID exists. Edit that file, or choose another ID.");
        }

        var problems = Parse.FitnessText.Problems(id, Template.Replace("{id}", id));
        if (problems.Count > 0)
        {
            throw new GateFailure(string.Join("\n      ", problems.Select(problem => problem[(problem.IndexOf(' ') + 1)..])));
        }

        Files.Write(path, Template.Replace("{id}", id));
        Surroundings.Print($"wrote {path}");
        Surroundings.Print("Next: describe the function in that file, write its command and set its severity. It is off until you do. `c-lean fitness` measures it.");
        return C6Hardening.Passed;
    }

    /// <summary>The fitness functions this repository adds, or how to add the first one.</summary>
    public static IReadOnlyList<string> Listed(IReadOnlyList<FitnessFunction> functions, Pen pen) =>
    [
        "",
        pen.Paint($"Fitness functions of this repository ({Layout.Fitness})", Art.Bold),
        .. functions.Select(function => $"  {function.Id,-IdWidth}  {pen.Paint($"{function.Severity.Name,-SeverityWidth}", RuleCatalogue.Colour(function.Severity))}  {Fitness.Limits(function)}  {function.Definition}"),
        functions.Count == 0 ? "  none. `c-lean fitness new <ID>` starts one." : "  `c-lean fitness new <ID>` starts another.",
        "",
    ];

    private const int SeverityWidth = 6;
    private const int IdWidth = 14;
}
