namespace Gate.Cli;

/// <summary>The agent hooks `c-lean init` installs.</summary>
internal static class HookTemplates
{
    public const string ClaudeCode = """
        {
          "hooks": {
            "PreToolUse": [
              {
                "matcher": "Read|Edit|Write|MultiEdit",
                "hooks": [{ "type": "command", "command": "c-lean hook" }]
              }
            ],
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
            ],
            "SessionStart": [
              {
                "matcher": "compact",
                "hooks": [{ "type": "command", "command": "c-lean hook" }]
              }
            ]
          }
        }

        """;

    /// <summary>
    /// The OpenCode plugin. It passes `c-lean hook` the events that hook reads: before an edit, to refuse one of a
    /// protected file, and after it, to add the findings to what the agent sees of its own edit. One file serves both
    /// plugin formats: OpenCode 2 reads `id` and `setup`, OpenCode 1 reads `server`.
    /// </summary>
    public const string OpenCode = """
        // @generated
        // Written by `c-lean init`. It asks `c-lean hook` before each edit by the agent, which refuses protected files,
        // and after it, which returns findings on the edited file. It gives fast feedback only; CI is the gate.
        // OpenCode 2 reads `id` and `setup` below; OpenCode 1 reads `server`.
        import { spawnSync } from "node:child_process"
        import { resolve } from "node:path"

        const WRITTEN = /^\*\*\* (?:Add|Update) File: (.+)$/gm
        const NAMED = /^\*\*\* (?:(?:Add|Update|Delete) File|Move to): (.+)$/gm

        const paths = (tool, args, patched) => {
          if (tool === "edit" || tool === "write" || tool === "multiedit") return [args?.filePath ?? args?.path]
          if (tool === "apply_patch" || tool === "patch") return [...String(args?.patchText ?? "").matchAll(patched)].map((match) => match[1].trim())
          return []
        }

        const answer = (call, name, file) => {
          const event = JSON.stringify({
            hook_event_name: name, agent: "opencode", session_id: call.session, cwd: call.directory,
            tool_name: call.tool, tool_input: { file_path: resolve(call.directory, file) },
          })
          const hook = spawnSync("c-lean", ["hook"], { input: event, encoding: "utf8" })
          return hook.status === 2 ? hook.stderr.trim() : ""
        }

        const answers = (call, name, patched) =>
          paths(call.tool, call.args, patched)
            .filter((file) => typeof file === "string" && file.length > 0)
            .map((file) => answer(call, name, file))
            .filter((text) => text.length > 0)

        const refuse = (call) => {
          const reasons = answers(call, "PreToolUse", NAMED)
          if (reasons.length > 0) throw new Error(reasons.join("\n"))
        }

        const found = (call) => answers(call, "PostToolUse", WRITTEN)

        const withFindings = (result, texts) => {
          const before = typeof result.content === "string" ? [{ type: "text", text: result.content }] : (result.content ?? [])
          return { ...result, content: [...before, ...texts.map((text) => ({ type: "text", text }))] }
        }

        export default {
          id: "c-lean",
          async setup(context) {
            const call = (event) => ({ directory: context.location.directory, session: event.sessionID, tool: event.tool, args: event.input })
            await context.tool.hook("execute.before", (event) => refuse(call(event)))
            await context.tool.hook("execute.after", (event) => {
              if (event.status !== "completed") return
              const texts = found(call(event))
              if (texts.length > 0) event.result = withFindings(event.result, texts)
            })
          },
          async server({ directory }) {
            const call = (input, args) => ({ directory, session: input.sessionID, tool: input.tool, args })
            return {
              "tool.execute.before": async (input, output) => refuse(call(input, output.args)),
              "tool.execute.after": async (input, output) => {
                const texts = found(call(input, input.args))
                if (texts.length > 0) output.output = [output.output, ...texts].join("\n\n")
              },
            }
          },
        }

        """;
}
