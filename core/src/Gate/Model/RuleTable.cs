namespace Gate.Model;

internal sealed record RuleEntry(string Id, string Definition, string Default, string Guidance)
{
    private const string LimitMark = "{limit}";

    public required Severity Severity { get; init; }

    /// <summary>The rule as the coding agent is told it before it writes: what to do, not what a violation looks like.</summary>
    public string Instruction { get; private init; } = "";

    /// <summary>The number the default starts with; null for a rule without a limit.</summary>
    public int? DefaultLimit => int.TryParse(new string(Default.TakeWhile(char.IsDigit).ToArray()), out var limit) ? limit : null;

    public RuleEntry Told(string instruction) => this with { Instruction = instruction };

    /// <summary>The instruction with the limit in force, for a rule that has one.</summary>
    public string InstructionAt(int? limit) => limit is { } number ? Instruction.Replace(LimitMark, number.ToString()) : Instruction;
}

/// <summary>The rule table of the spec, for `c-lean explain` and for defaults. Kept equal to spec/rules.yaml by the corpus harness.</summary>
internal static class RuleTable
{
    public static readonly IReadOnlyList<RuleEntry> Entries =
    [
        Block("SZ01", "Function body SLOC must not exceed the limit", "30", "Split the function at a point where the extracted part has a name that is not a restatement of its body.")
            .Told("Keep every function body to {limit} lines or fewer, not counting blank lines and comments. Split a longer one where the extracted part has a clear name of its own."),
        Block("SZ02", "Cognitive complexity of a function must not exceed the limit", "15", "Replace nested conditions with guard clauses, or move a whole decision into a named function.")
            .Told("Keep the cognitive complexity of every function at {limit} or lower. Handle special cases first with early returns, and move a whole decision into a named function."),
        Block("SZ03", "Nesting depth of control structures in a function must not exceed the limit", "3", "Return early, or move the inner structure into a named function.")
            .Told("Nest conditions, loops and `try` blocks at most {limit} deep. Return early instead of nesting further."),
        Block("SZ04", "A function must not declare more parameters than the limit", "4", "Group parameters that travel together into one type.")
            .Told("Give a function at most {limit} parameters. Group values that belong together into one type."),
        Warn("SZ05", "Type SLOC must not exceed the limit", "200", "Move one responsibility of the type into a type of its own.")
            .Told("Keep every class or other type to {limit} lines or fewer, not counting blank lines and comments. Move a separate responsibility into a type of its own."),
        Report("SZ06", "A source line must not exceed the limit in characters", "120", "Break the expression at its outermost operator, or name a part of it.")
            .Told("Keep every line of code to {limit} characters or fewer."),
        Block("AR01", "Flag parameter: a boolean or enum parameter must not be the condition of a branch in the function body", "on", "Write one function per branch and let the caller choose.")
            .Told("Do not branch on a boolean or enum parameter. Write one function per case and let the caller choose."),
        Block("AR02", "Output parameter: a function must not return data by writing through a parameter. Exempt: the language's standard try-parse pattern", "on", "Return the data, as a record if there are several values.")
            .Told("Return results. Do not hand data back by changing a parameter, except in the language's standard try-parse pattern."),
        Block("FX01", "Effect APIs (clock, file system, network, console, randomness, environment, mutable global state) may be called only inside components marked as effect components in the architecture model", "on", "Move the call into an effect component and pass its result in.")
            .Told("Use the clock, file system, network, console, randomness, environment variables and mutable global state only in components marked as effect components in `architecture.yaml`. Everywhere else, take the value as a parameter."),
        Warn("FX02", "Command-query separation: a function that returns a value must not assign to instance, static or module state", "on", "Split it into a command that changes state and a query that returns the value.")
            .Told("Let a function either change instance, static or module state, or return a value. Do not do both in one function."),
        Warn("FX03", "A function must not mutate an object it received as an argument", "on", "Build and return a new object.")
            .Told("Do not modify an object you received as an argument. Build a new one and return it."),
        Block("DU01", "A change must not introduce a statement sequence whose normalized hash equals another sequence in production code", "6 statements", "Call the existing code, or extract the shared sequence into one function used by both places.")
            .Told("Reuse the code that is there. Do not repeat a sequence of {limit} or more statements, not even with other names or values; move it into one function and call that."),
        Block("ER01", "A catch block must not be empty and must not only log", "on", "Handle the error, rethrow it, or do not catch it.")
            .Told("In every catch block, handle the error or rethrow it. Do not leave it empty, only log, or log and then just return or continue."),
        Block("ER02", "Null must not be returned or passed where the type system can express absence. The language's strict null checking is enabled with its warnings as errors", "on", "Declare the type as optional, or return an empty value of the type.")
            .Told("Return or pass null only where the declared type allows it. Otherwise declare the type as optional or use an empty value. Keep strict null checking on, with its warnings as errors."),
        Report("ER03", "A function with side effects must not signal failure through a boolean or integer return value", "on", "Throw, or return a result type that names the failure.")
            .Told("When a function with side effects fails, throw an exception or return a result type that names the failure. Do not signal it with `false` or an error number."),
        Warn("CP01", "Law of Demeter: a member-access chain must not pass through more than one behavioural object defined in the solution. Exempt: data records, standard-library types, fluent calls returning the receiver's type", "1", "Pass the needed collaborator or data directly, or move behaviour to its owner; avoid adding forwarding-only layers.")
            .Told("Ask the object you hold for what you need. Do not reach through more than {limit} other object with behaviour in one chain. Chains through data records, standard-library types and fluent calls are fine."),
        Block("DC01", "A non-public symbol must be referenced by production code", "on", "Delete the symbol.")
            .Told("Delete every private symbol that production code does not use. Use in tests does not count."),
        Block("DC02", "Comments must not contain code", "on", "Delete the commented-out code; version control keeps it.")
            .Told("Do not leave commented-out code. Delete it."),
        Report("DC03", "A numeric literal other than -1, 0 and 1 must be a named constant in production code", "on", "Give the number a name that says what it means.")
            .Told("Give every number in production code other than -1, 0 and 1 a name: make it a constant, or put it in a named constant table."),
        Warn("FR01", "An abstraction with exactly one production implementation and exactly one production consumer must sit on a boundary declared in the architecture model", "on", "Use the implementation directly, or declare the boundary in architecture.yaml.")
            .Told("Do not add an interface or abstract class that has one implementation and one consumer, unless it sits on a boundary declared in `architecture.yaml`. Use the implementation directly."),
        Warn("FR02", "Pass-through: a function whose body is one call that forwards at least 80% of its parameters. Exempt: anonymous functions and direct effect-API wrappers in effect components", "80%", "Keep direct effect wrappers in effect components; elsewhere call the target directly or add meaningful behaviour.")
            .Told("Do not write a function whose whole body is one call that passes on {limit}% or more of its own parameters unchanged. Call the target directly. Anonymous functions, and direct wrappers of an effect API in an effect component, are fine."),
        Warn("FR03", "Extract balance: single-caller functions added minus single-caller functions removed in one change must not exceed the limit", "5", "Inline the extractions that only restate their body.")
            .Told("Extract a function because its name adds meaning, not to make another one shorter. In one change, add at most {limit} more functions with a single caller than you remove."),
        Report("FR04", "Indirection depth: in-solution call frames from an entry point to the first effect call", "6", "Remove layers that only forward.")
            .Told("Keep the path from an entry point to its first effect at {limit} functions or fewer, counting both ends. Remove layers that only forward."),
        Warn("NM01", "Glossary: an identifier must not use a word the glossary lists as a banned synonym of a domain term", "on", "Rename the identifier to the glossary's term.")
            .Told("Name things with the terms of the glossary. Do not use a word that it lists as a banned synonym."),
        Block("TS01", "A test must contain at least one assertion", "on", "Assert on the observable result of the code under test.")
            .Told("Assert something in every test."),
        Block("TS02", "A test must not assert only on values it configured a test double to return", "on", "Assert on what the production code did with the value.")
            .Told("Assert on what the production code returned or did. Do not write a test that only checks values you told a test double to return."),
        Block("TS03", "DU01 applied to test code", "4 statements", "Move the repeated arrangement into one helper or a parameterized test.")
            .Told("Do not repeat a sequence of {limit} or more statements in tests. Move it into a helper or a parameterized test."),
        Report("TS04", "A test must not assert only on constants, on a value compared with itself, or on a value merely being present", "on", "Assert on the exact value or effect the code under test should produce.")
            .Told("Assert on the exact result. A test that only checks `true`, a value against itself, or that something is not null passes for almost any code."),
        Report("TS05", "A test must not assert only on the calls its test doubles received", "on", "Also assert on what the code under test returned or changed, unless the call itself is the behaviour.")
            .Told("Assert on what the code returns or changes, and use real collaborators where they are fast. Check only the calls on a test double when the call itself is the behaviour, such as sending a message."),
        Report("TS06", "A test must not depend on the real clock, unseeded randomness, a remote host or a file it writes at a fixed path", "on", "Pass a fixed time or a seeded generator in, replace the remote host, and write to a temporary directory the test framework cleans up.")
            .Told("Keep tests repeatable: use a fixed or fake time, seeded randomness, no remote hosts, no sleeping, and temporary directories instead of fixed paths."),
        Block("HD01", "An inline suppression must name the rule ID, a reason, an expiry date and an approver", "on", "Use `gate:allow <RULE-ID> reason=\"...\" expires=<YYYY-MM-DD> approver=<name>`, or fix the finding.")
            .Told("Do not write an inline suppression without its rule ID, a reason, an expiry date and an approver."),
        Block("HD02", "A change by the implementer must not touch a protected path", "on", "Revert the edit. If the task cannot be done without it, run `c-lean conflict`.")
            .Told("Do not edit a protected path."),
        Block("HD03", "A change must not modify or delete existing tests unless its change record declares it", "on", "Restore the test, or have the change record declare it before implementation.")
            .Told("Do not change or delete an existing test unless your change record declares it."),
        Block("GR01", "Every call target must resolve: annotate every parameter, and define or import what you call", "on", "Annotate the parameter the call is made on, or define or import the function it names.")
            .Told("In Python, annotate every parameter, and define or import everything you call."),
    ];

    private static RuleEntry Block(string id, string definition, string limit, string guidance) =>
        new(id, definition, limit, guidance) { Severity = Severities.Block };

    private static RuleEntry Warn(string id, string definition, string limit, string guidance) =>
        new(id, definition, limit, guidance) { Severity = Severities.Warn };

    private static RuleEntry Report(string id, string definition, string limit, string guidance) =>
        new(id, definition, limit, guidance) { Severity = Severities.Report };
}
