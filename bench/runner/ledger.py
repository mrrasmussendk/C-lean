"""The money. The wrapper in the container appends to spend.jsonl; this side reads it and hands out limits."""
import json
import uuid


class Ledger:
    def __init__(self, directory):
        self.directory = directory
        directory.mkdir(parents=True, exist_ok=True)

    def calls(self):
        """The last word on every call of Claude Code. One that never reported its cost counts with its whole limit."""
        path = self.directory / "spend.jsonl"
        entries = [json.loads(line) for line in path.read_text().splitlines()] if path.exists() else []
        launches = self.launches()
        return list({(entry["launch"], entry["call"]): entry | {"run": launches.get(entry["launch"], "")} for entry in entries}.values())

    def launches(self):
        path = self.directory / "launches.jsonl"
        return {entry["id"]: entry["run"] for entry in map(json.loads, path.read_text().splitlines())} if path.exists() else {}

    def spent(self, run=None):
        return sum(call["usd"] for call in self.calls() if run in (None, call["run"]))

    def allow(self, run, usd, checkpoints):
        """Names the run that starts now, the most it may cost and the checkpoints it has to go. Returns the id of the launch."""
        launch = {"id": uuid.uuid4().hex, "run": run, "usd": usd, "checkpoints": checkpoints}
        with (self.directory / "launches.jsonl").open("a") as launches:
            launches.write(json.dumps(launch) + "\n")
        (self.directory / "launch.json").write_text(json.dumps(launch))
        return launch["id"]

    def last_call(self, launch):
        calls = [call for call in self.calls() if call["launch"] == launch]
        return calls[-1] if calls else None
