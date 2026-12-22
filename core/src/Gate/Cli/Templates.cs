namespace Gate.Cli;

/// <summary>The files `c-lean init` and `c-lean change new` write.</summary>
internal static class Templates
{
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
          runtime_budget_seconds: 5
          # Per language: the project's own test command. It must write JUnit XML to $GATE_JUNIT and
          # should run only the files in $GATE_TEST_FILES when that is not empty. `c-lean check` runs it
          # once for the suite, once per mutant of the changed lines, and once instrumented for traces.
          commands: {}
          # Per language: run once in a fresh checkout before the tests (restore, install).
          setup: {}
        judge:
          mode: advisory
          votes: 5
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

    public const string Hooks = """
        {
          "hooks": {
            "PostToolUse": [
              {
                "matcher": "Edit|Write|MultiEdit",
                "hooks": [{ "type": "command", "command": "c-lean hook" }]
              }
            ],
            "Stop": [
              {
                "hooks": [{ "type": "command", "command": "c-lean hook" }]
              }
            ]
          }
        }

        """;

    /// <summary>
    /// The OpenCode plugin. After an edit it passes `c-lean hook` the event that hook reads, and adds the findings to
    /// what the agent sees of its own edit. One file serves both plugin formats: OpenCode 2 reads `id` and `setup`,
    /// OpenCode 1 reads `server`.
    /// </summary>
    public const string OpenCodePlugin = """
        // @generated
        // Written by `c-lean init`. After each edit by the agent it checks the edited file with `c-lean hook`
        // and adds the findings to the result of the edit. It gives fast feedback only; CI is the gate.
        // OpenCode 2 reads `id` and `setup` below; OpenCode 1 reads `server`.
        import { spawnSync } from "node:child_process"
        import { resolve } from "node:path"

        const PATCHED = /^\*\*\* (?:Add|Update) File: (.+)$/gm

        const edited = (tool, args) => {
          if (tool === "edit" || tool === "write" || tool === "multiedit") return [args?.filePath ?? args?.path]
          if (tool === "apply_patch" || tool === "patch") return [...String(args?.patchText ?? "").matchAll(PATCHED)].map((match) => match[1].trim())
          return []
        }

        const findings = (directory, file) => {
          const event = JSON.stringify({ cwd: directory, tool_input: { file_path: resolve(directory, file) } })
          const hook = spawnSync("c-lean", ["hook"], { input: event, encoding: "utf8" })
          return hook.status === 2 ? hook.stderr.trim() : ""
        }

        const found = (directory, tool, args) =>
          edited(tool, args)
            .filter((file) => typeof file === "string" && file.length > 0)
            .map((file) => findings(directory, file))
            .filter((text) => text.length > 0)

        const withFindings = (result, texts) => {
          const before = typeof result.content === "string" ? [{ type: "text", text: result.content }] : (result.content ?? [])
          return { ...result, content: [...before, ...texts.map((text) => ({ type: "text", text }))] }
        }

        export default {
          id: "c-lean",
          async setup(context) {
            await context.tool.hook("execute.after", (event) => {
              if (event.status !== "completed") return
              const texts = found(context.location.directory, event.tool, event.input)
              if (texts.length > 0) event.result = withFindings(event.result, texts)
            })
          },
          async server({ directory }) {
            return {
              "tool.execute.after": async (input, output) => {
                const texts = found(directory, input.tool, input.args)
                if (texts.length > 0) output.output = [output.output, ...texts].join("\n\n")
              },
            }
          },
        }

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
