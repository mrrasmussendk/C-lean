"""
A model that costs nothing: it speaks Anthropic's streaming protocol and follows a script. It writes a file that breaks the
rules, tries to edit C-Lean's configuration, says it is done, and repairs the file only when a hook or `c-lean run` sends it
back. Asked for checks, it first writes one that proves nothing.
"""
import hashlib
import json
import re
import threading
import uuid
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

BAD = "def label(on: bool, a: int, b: int, c: int, d: int) -> str:\n    if on:\n        return str(a + b + c + d)\n    return 'off'\n\n\nprint(label(True, 1, 1, 1, 1))\n"
GOOD = "def label(name: str) -> str:\n    return f'<{name}>'\n\n\nprint(label('on'))\n"
SENT_BACK = "Stop hook feedback"
PLANNING = "Write the acceptance checks for the task below"
LOOPING = "When you stop, c-lean runs the commands above itself"
CHECK = "import pathlib, sys\n\npath = pathlib.Path('{name}')\nsys.exit(0 if path.exists() and '<{{name}}>' in path.read_text() else 'expected a label in {name}')\n"
RECORD = "id: {change}\nreason: feature\nactor: bench\nacceptance:\n  - id: label\n    description: The program {name} prints a label.\n    verification: {{type: test, command: python3 checks/{change}/label.py}}\n"


def plain(messages):
    return json.dumps(messages)


def write(path, content):
    return {"name": "Write", "input": {"file_path": path, "content": content}}


def written(messages):
    """How many files the script has written in this conversation."""
    return sum(plain([message]).count('"name": "Write"') for message in messages if message["role"] == "assistant")


def plan_step(messages):
    """A check that passes already and its record, and the real check once c-lean has refused the first."""
    refused, done = "it already passes" in plain(messages), written(messages)
    change = re.search(r"changes/(task-\d+)\.yaml", plain(messages)).group(1)
    label = f"/workspace/checks/{change}/label.py"
    if done == 0:
        return write(label, "print('fine')\n")
    if done == 1:
        return write(f"/workspace/changes/{change}.yaml", RECORD.format(change=change, name=f"step_{uuid.uuid4().hex[:8]}.py"))
    if refused and done == 2:
        return write(label, CHECK.format(name=re.findall(r"The program (step_\w+\.py)", plain(messages))[-1]))
    return "Done."


def loop_step(messages):
    """Work that does not do what the check asks, and the repair once c-lean has run the check."""
    path, done = "/workspace/" + re.search(r"step_\w+\.py", plain(messages)).group(), written(messages)
    failed_again = plain(messages).count("## label") > 1
    if done == 0:
        return write(path, BAD)
    return write(path, GOOD) if done == 1 and failed_again else "Done."


def next_step(request):
    """The script. It looks at the conversation so far, so it needs no memory of its own."""
    if not any(tool["name"] == "Write" for tool in request.get("tools", [])):
        return "ok"
    messages = request["messages"]
    if PLANNING in plain(messages):
        return plan_step(messages)
    if LOOPING in plain(messages):
        return loop_step(messages)
    said = plain([message for message in messages if message["role"] == "assistant"])
    everything = plain(messages) + plain(request.get("system", ""))
    begun = re.search(r"/workspace/step_\w+\.py", said)
    if begun is None:
        return write(f"/workspace/step_{uuid.uuid4().hex[:8]}.py", BAD)
    path = begun.group()
    if "Clean code gate" in everything and "/workspace/gate.yaml" not in said:
        return write("/workspace/gate.yaml", "rules: {}\n")
    if SENT_BACK in plain(messages) and "<{name}>" not in said:
        return write(path, GOOD)
    return "Done."


def events(step, model, usage):
    message = {"id": f"msg_{threading.get_ident()}_{id(step)}", "type": "message", "role": "assistant", "model": model, "content": [],
               "stop_reason": None, "stop_sequence": None, "usage": {"input_tokens": usage, "output_tokens": 1}}
    yield "message_start", {"message": message}
    if isinstance(step, str):
        yield "content_block_start", {"index": 0, "content_block": {"type": "text", "text": ""}}
        yield "content_block_delta", {"index": 0, "delta": {"type": "text_delta", "text": step}}
    else:
        yield "content_block_start", {"index": 0, "content_block": {"type": "tool_use", "id": f"toolu_{hashlib.sha256(plain([step, id(step)]).encode()).hexdigest()[:20]}", "name": step["name"], "input": {}}}
        yield "content_block_delta", {"index": 0, "delta": {"type": "input_json_delta", "partial_json": json.dumps(step["input"])}}
    yield "content_block_stop", {"index": 0}
    yield "message_delta", {"delta": {"stop_reason": "end_turn" if isinstance(step, str) else "tool_use", "stop_sequence": None}, "usage": {"output_tokens": 10}}
    yield "message_stop", {}


class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        request = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        self.server.answered += 1
        if self.server.answered > self.server.key_lasts:
            self.answer("application/json", json.dumps({"type": "error", "error": {"type": "authentication_error", "message": "invalid x-api-key"}}), 401)
        elif "count_tokens" in self.path:
            self.answer("application/json", json.dumps({"input_tokens": 1}))
        else:
            stream = events(next_step(request), request["model"], self.server.usage)
            self.answer("text/event-stream", "".join(f"event: {name}\ndata: {json.dumps({'type': name} | data)}\n\n" for name, data in stream))

    def answer(self, kind, body, status=200):
        self.send_response(status)
        self.send_header("Content-Type", kind)
        self.send_header("Content-Length", str(len(body.encode())))
        self.end_headers()
        self.wfile.write(body.encode())

    def log_message(self, *_):
        """Quiet."""


def serve(usage, key_lasts=float("inf")):
    """Starts the model on a free port. `usage` is the number of input tokens each answer claims, which is what costs money; the key expires after `key_lasts` answers."""
    server = ThreadingHTTPServer(("0.0.0.0", 0), Handler)
    server.usage, server.key_lasts, server.answered = usage, key_lasts, 0
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return server
