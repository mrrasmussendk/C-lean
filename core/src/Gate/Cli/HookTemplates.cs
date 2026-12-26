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
                "matcher": "Bash",
                "hooks": [{ "type": "command", "command": "c-lean hook --ahead", "if": "Bash(git *)", "asyncRewake": true, "timeout": 3600 }]
              },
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
                "matcher": "startup|resume|clear",
                "hooks": [{ "type": "command", "command": "c-lean hook --ahead", "asyncRewake": true, "timeout": 3600 }]
              },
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
    /// protected file, after it, to add the findings to what the agent sees of its own edit, and when the agent
    /// finishes, to send it back. One file serves both plugin formats: OpenCode 2 reads `id` and `setup`, OpenCode 1
    /// reads `server`. Only OpenCode 1 tells a plugin that the agent has finished.
    /// </summary>
    public const string OpenCode = """
        // @generated
        // Written by `c-lean init`. It asks `c-lean hook` before each edit by the agent, which refuses protected files,
        // and after it, which returns findings on the edited file. When the agent finishes, it sends the agent back while
        // findings are left. It gives fast feedback only; CI is the gate.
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

        const ask = (event) => {
          const hook = spawnSync("c-lean", ["hook"], { input: JSON.stringify({ agent: "opencode", ...event }), encoding: "utf8" })
          return { found: hook.status === 2 ? hook.stderr.trim() : "", said: hook.status === 0 ? hook.stdout.trim() : "" }
        }

        const answer = (call, name, file) => ask({
          hook_event_name: name, session_id: call.session, cwd: call.directory,
          tool_name: call.tool, tool_input: { file_path: resolve(call.directory, file) },
        }).found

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

        // A cancelled answer may not carry its error yet when the session goes idle, but it has no finish reason either.
        const ended = (reason) => Boolean(reason) && reason !== "tool-calls"

        const written = (message) => message.parts.filter((part) => part.type === "text").map((part) => part.text).join("\n")

        // The session's agent has nothing left to do. A subagent answers to its own agent, and one that was stopped by the
        // user or by an error has not finished. `sent` holds what each session was last sent back with: when that is still
        // the last thing the agent was asked, this is another attempt and not a new task.
        const finished = async (client, directory, session, sent) => {
          const path = { id: session }
          if ((await client.session.get({ path })).data?.parentID) return
          const messages = (await client.session.messages({ path })).data ?? []
          const asked = messages.findLast((message) => message.info.role === "user")
          const last = messages.at(-1)
          if (!asked || last.info.role !== "assistant" || last.info.error || !ended(last.info.finish)) return
          const again = sent.has(session) && sent.get(session) === written(asked)
          const { found, said } = ask({ hook_event_name: "Stop", session_id: session, cwd: directory, stop_hook_active: again })
          if (said) await client.tui.showToast({ body: { message: JSON.parse(said).systemMessage, variant: "warning" } })
          if (!found) return sent.delete(session)
          sent.set(session, found)
          const { agent, model } = asked.info
          await client.session.promptAsync({ path, body: { agent, model, parts: [{ type: "text", text: found }] } })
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
          async server({ directory, client }) {
            const sent = new Map()
            const call = (input, args) => ({ directory, session: input.sessionID, tool: input.tool, args })
            return {
              event: async ({ event }) => {
                if (event.type === "session.idle") await finished(client, directory, event.properties.sessionID, sent)
              },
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
