namespace Gate.Cli;

/// <summary>The files `c-lean init` and `c-lean change new` write.</summary>
internal static class Templates
{
    /// <summary>The lines of a new gate.yaml that `c-lean init` replaces once it knows how the tests run.</summary>
    public const string NoCommands = "\n  commands: {}\n";
    public const string NoSetup = "\n  setup: {}\n";

    /// <summary>A section with a shell command per language, single-quoted so that YAML changes nothing in it.</summary>
    public static string Entries(string section, IEnumerable<(string Language, string Command)> commands)
    {
        var lines = commands.Where(entry => entry.Command.Length > 0).Select(entry => $"    {entry.Language}: '{entry.Command.Replace("'", "''")}'\n").ToList();
        return lines.Count == 0 ? $"\n  {section}: {{}}\n" : $"\n  {section}:\n{string.Concat(lines)}";
    }

    public const string ChangeRecord = """
        # Commit this record before implementation. Human approval is optional unless
        # gate.yaml enables require_human_approval or verified GitHub reviews.
        id: '{id}'
        # Exactly one of: feature, fix, refactor, dependency, performance, compliance.
        reason: feature
        # Who asked for the change.
        actor:
        # Write sentences for a reviewer or replace [] with items like these.
        #   - id: total
        #     description: The invoice includes sales tax
        #     verification: {type: test, command: tools/verify-invoice}
        #   - id: layout
        #     description: The printed total is easy to find
        #     verification: {type: human}
        acceptance: []
        delta:
          add: []
          remove: []
        tests:
          modify: []
          delete: []

        """;

    public const string Config = """
        spec: 1.0
        languages: [{languages}]
        # Git names or addresses of whoever writes the code. A commit counts as theirs when one of these is in its
        # author or in a Co-authored-by trailer, so an agent that commits under your name is still recognised.
        implementers: [agent-bot, noreply@anthropic.com]
        # Set to true to require a non-implementer's approval before implementation.
        # Run `c-lean instructions` after changing this setting.
        require_human_approval: false
        # Configuring GitHub reviews also requires approval, regardless of the flag. Use github.com logins and protect the target branch.
        # approvals:
        #   repository: owner/project
        #   reviewers: [alice, bob]
        #   required: 1
        paths:
          tests: ["**/tests/**", "**/test/**", "**/__tests__/**", "**/*.Tests/**", "**/*Tests.cs", "**/*.test.ts", "**/*.spec.ts",
                  "**/*.test.js", "**/*.spec.js", "**/*.test.jsx", "**/*.spec.jsx", "**/*.test.mjs", "**/*.spec.mjs",
                  "**/*.test.cjs", "**/*.spec.cjs", "**/test_*.py", "**/*_test.py"]
          generated: ["**/generated/**", "**/*.g.cs", "**/*.generated.*"]
          # Folders and files the gate leaves alone, e.g. [legacy, "src/Migrations", "**/vendor"].
          # The file .c-leanignore, one entry per line, adds to this list.
          excluded: []
        packages:
        {packages}
        {rules}
        tests:
          # A changed line that no test reaches: block, warn, report or off.
          uncovered: block
          # Per language: the project's own test command. It must write JUnit XML to $GATE_JUNIT and
          # should run only the files in $GATE_TEST_FILES when that is not empty. `c-lean check` runs it
          # once for the suite, once per mutant of the changed lines, and once instrumented for traces.
          commands: {}
          # Per language: run once in a fresh checkout before the tests (restore, install).
          setup: {}
        judge:
          mode: advisory
          votes: 5
        # How the agent hooks behave. The finish check sends an agent back this many times while findings are left.
        # guidance: scoped tells Claude Code about a component when it opens a file there, not all of them up front.
        # ahead: true runs the tests and mutants of each commit in the background, so the check at the end is short.
        hooks:
          finish_attempts: 5
          guidance: full
          ahead: true
        protected:
          - gate.yaml
          - .c-leanignore
          - architecture.yaml
          - gate.lock
          - .gate/**
          - changes/**
          - corpus/**
          - .github/**
        {agentFiles}
          - .editorconfig
          - "**/.eslintrc*"
          - "**/eslint.config.*"
          - "**/Directory.Build.props"

        """;

    public const string Ignore = """
        # Folders and files the gate leaves alone: one per line, like a .gitignore. A protected file.
        # An entry covers itself and everything under it. Examples:
        #   legacy/
        #   src/Migrations
        #   **/vendor
        #   **/*.designer.cs

        """;

    public const string MutationIgnore = """
        # Mutants the gate does not require a test to kill. A protected file.
        # Each entry may give `path` (glob), `mutator` and `context` (logging or guard).
        ignore:
          - {context: logging}
          - {context: guard}

        """;

    public const string Ignored = """
        out/
        base/
        corpus-out/
        edit/
        log/

        """;

    public const string ProvisionalArchitecture = """
        components:
          - name: all
            paths: ["**"]
        edges: []

        """;
}
