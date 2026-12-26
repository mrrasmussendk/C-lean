using Gate.Collect;
using Gate.Contracts;
using Gate.Effects;

namespace Gate.Cli;

/// <summary>One thing a repository needs before the gate works in it: whether it is there, and the command that puts it there.</summary>
internal sealed record SetupStep(bool Done, string What, string How);

/// <summary>`c-lean help`, and the next step the gate suggests after a command: what a newcomer runs next, and why.</summary>
internal static class Guide
{
    private const int CommandWidth = 18;
    public static int Help(IReadOnlyList<string> arguments, IReadOnlyList<string> words)
    {
        if (words.Count > 0)
        {
            return Group(arguments, string.Join(' ', words));
        }
        var pen = Pen();
        var caption = $"the clean code gate, version {DoctorCommand.CoreVersion} (spec {DoctorCommand.SpecVersion})";
        PrintAll(Surroundings.Watched() ? [.. Art.Banner(pen, caption), ""] : [$"C-Lean: {caption}.", ""]);
        PrintAll(["Start: c-lean init -> c-lean doctor -> c-lean change new <id>", "", "Commands:"]);
        PrintAll(CommandCatalogue.Entries.Select(entry => $"  {entry.Name,-CommandWidth} {entry.Description}"));
        PrintAll(["  help <command>     Show command usage and options.", "", "Options:"]);
        PrintAll(CommandCatalogue.Global.Select(OptionLine));
        PrintAll(["", "Use c-lean <command> --help for details. Exit codes: 0 pass, 1 blocked, 2 error, 3 conflict.", ""]);
        PrintAll(ProgressOrReason(Options.Value(arguments, Options.RootOption, Options.Here), pen));
        return C6Hardening.Passed;
    }

    public static int Group(IReadOnlyList<string> arguments, string name)
    {
        var exact = CommandCatalogue.Entries.FirstOrDefault(entry => entry.Name == name);
        var children = CommandCatalogue.Entries.Where(entry => entry.Name.StartsWith(name + " ")).ToList();
        if (exact is null && children.Count == 0)
        {
            throw new GateFailure($"'{name}' is not a command. Run `c-lean help` to list commands.");
        }
        PrintAll(exact is null ? [$"Commands for c-lean {name}:"] : [$"Usage: {exact.Usage}", "", exact.Description, "", "Options:"]);
        PrintAll(exact is null ? [] : CommandCatalogue.Global.Concat(exact.Options).Select(OptionLine));
        PrintAll(children.Select(entry => $"  {entry.Usage}  {entry.Description}"));
        PrintAll(["", "Exit codes: 0 pass, 1 blocked, 2 error, 3 conflict."]);
        return C6Hardening.Passed;
    }

    private static string OptionLine(CommandOption option) =>
        $"  {option.Name}{(option.Value.Length > 0 ? $" <{option.Value}>" : "")}  {option.Description}";

    public static int Version()
    {
        Surroundings.Print($"{DoctorCommand.CoreVersion} spec {DoctorCommand.SpecVersion}");
        return C6Hardening.Passed;
    }

    /// <summary>Help is what a person asks for when something is wrong, so a file that cannot be read is said, not thrown.</summary>
    private static IReadOnlyList<string> ProgressOrReason(string root, Pen pen)
    {
        try
        {
            return Progress(root, pen);
        }
        catch (GateFailure failure)
        {
            return [pen.Paint("Setup in this repository", Art.Bold), $"  cannot be shown: {failure.Message}"];
        }
    }

    /// <summary>The setup checklist of this repository, and under it the one command that moves it forward.</summary>
    public static IReadOnlyList<string> Progress(string root, Pen pen)
    {
        var above = RootAbove(root);
        if (above.Length > 0)
        {
            return [$"This directory is inside a repository the gate is set up in. Run c-lean from its root, {above}, or pass --root {above}."];
        }

        var steps = Steps(root);
        var next = steps.Where(step => !step.Done).Select(step => step.How).FirstOrDefault("c-lean check");
        return
        [
            pen.Paint($"Setup in this repository ({steps.Count(step => step.Done)} of {steps.Count} done)", Art.Bold),
            .. steps.Select(step => step.Done ? Art.Ticked(pen, step.What) : Art.Unticked(pen, step.What, step.How)),
            "",
            $"{pen.Paint("Next step:", Art.Bold)} {next}",
        ];
    }

    /// <summary>What a human still edits after `c-lean init`; the checklist cannot see whether these were reviewed.</summary>
    public static IReadOnlyList<string> AfterInit(string root, Pen pen) =>
    [
        "",
        .. Progress(root, pen),
        "",
        "Also review, then commit; these files are protected from the implementer:",
        $"  {Layout.Config}: `tests.commands`, how your tests run.",
        $"  {Layout.Architecture}: the drafted components and the dependencies allowed between them.",
        $"  {Layout.Baseline}: the existing violations, to accept or to fix. New ones block.",
        "",
        "`c-lean doctor` shows what is installed; `c-lean help` lists every command.",
    ];

    /// <summary>How to install the package of a language whose command did not answer.</summary>
    public static string Missing(string language) =>
        language == "csharp"
            ? "note: gate-csharp is not installed. Install it with `dotnet tool install --global C-Lean.CSharp`, or run the gate's install.sh."
            : $"note: gate-{language} is not installed. Run the gate's install.sh; it installs the package of every language whose toolchain is on this machine.";

    public static string AfterNewChange(string id, Model.Config config) =>
        "Fill in the reason, actor, acceptance criteria, delta and test changes. Commit the record before implementation. "
        + (config.RequireHumanApproval
            ? $"Wait for a non-implementer to run `c-lean change approve {id}` and commit the approval."
            : "Human approval is optional. You can implement after committing the record.");

    /// <summary>What the approver still does: the approval is text until they commit it, and a new edge must be in the model.</summary>
    public static IReadOnlyList<string> AfterApproval(string approver, IReadOnlyList<Model.ComponentEdge> unmodelled) =>
    [
        $"approved as {approver}. Commit the file yourself: the gate counts an approval only when the last commit that changed the record is not an implementer's.",
        .. unmodelled.Select(edge => $"Also add `{{from: {edge.From}, to: {edge.To}}}` to `edges` in {Layout.Architecture}, in the same commit: the record adds that edge and the model does not allow it yet."),
    ];

    /// <summary>Colours for a person watching a terminal, none for anyone else.</summary>
    public static Pen Pen() => Surroundings.Watched() ? Cli.Pen.Colours : Cli.Pen.Plain;

    private static IReadOnlyList<SetupStep> Steps(string root)
    {
        var configured = Files.Exists(Path.Combine(root, Layout.Config));
        var config = configured ? InputReader.Config(root) : InputReader.Unpinned;
        var untested = config.Languages.Where(language => !config.Tests.Commands.ContainsKey(language)).ToList();
        return
        [
            new(configured, $"{Layout.Config} written", "c-lean init"),
            new(Files.Exists(Path.Combine(root, Layout.Architecture)), $"{Layout.Architecture} drafted", "c-lean init"),
            new(IsRepository(root), "inside a git repository", "git init, then commit"),
            new(configured && untested.Count == 0, "test command set for each language", $"edit tests.commands in {Layout.Config}{Named(untested)}"),
            new(Files.Count(Path.Combine(root, Layout.Records)) > 0, "first change described", "c-lean change new <id>"),
        ];
    }

    /// <summary>The nearest directory above this one that holds a gate.yaml, when this one holds none; else empty.</summary>
    public static string RootAbove(string root)
    {
        var here = Files.Absolute(root);
        var parents = Enumerable.Range(1, here.Count(letter => letter == Path.DirectorySeparatorChar))
            .Select(steps => Files.Absolute(Path.Combine(here, string.Join(Path.DirectorySeparatorChar, Enumerable.Repeat("..", steps)))));
        return Files.Exists(Path.Combine(here, Layout.Config)) ? "" : parents.FirstOrDefault(parent => Files.Exists(Path.Combine(parent, Layout.Config)), "");
    }

    private static string Named(IReadOnlyList<string> languages) =>
        languages.Count == 0 ? "" : $" ({string.Join(", ", languages)})";

    private static bool IsRepository(string root) =>
        Files.Exists(Path.Combine(root, GitDirectory)) || Files.Count(Path.Combine(root, GitDirectory)) > 0;

    private static void PrintAll(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            Surroundings.Print(line);
        }
    }

    private const string GitDirectory = ".git";
}
