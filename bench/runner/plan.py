"""What to run. Written down on the first start; later starts of the same name must ask for the same thing."""
import json
from dataclasses import asdict, dataclass

import yaml

from . import setup
from .errors import BenchError

RESULTS = setup.BENCH / "results"


@dataclass(frozen=True)
class Plan:
    name: str
    model: str
    thinking: str
    arms: list
    problems: list
    repeats: int
    c_lean: str
    claude_code: str = setup.CLAUDE_CODE

    @property
    def directory(self):
        return RESULTS / self.name

    def runs(self):
        """Every arm takes its turn on a problem before the next problem starts, and a different arm goes first each time."""
        order = []
        for repeat in range(1, self.repeats + 1):
            for index, problem in enumerate(self.problems):
                first = (index + repeat - 1) % len(self.arms)
                order += [f"{problem}/{arm}/{repeat}" for arm in self.arms[first:] + self.arms[:first]]
        return order


def problems(name):
    lists = yaml.safe_load((setup.BENCH / "problems.yaml").read_text())
    if set(lists["tuning"]) & set(lists["held_out"]):
        raise BenchError("bench/problems.yaml has a problem in both the tuning and the held-out list.")
    return lists[name]


def from_options(options):
    wanted = Plan(options.name or options.problems, options.model, options.thinking, options.arms, problems(options.problems), options.repeats, setup.version())
    return store(wanted), options.cap


def store(wanted):
    path = wanted.directory / "plan.json"
    if not path.exists():
        wanted.directory.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(asdict(wanted), indent=2) + "\n")
        return wanted
    known = load(wanted.name)
    different = [key for key, value in asdict(wanted).items() if asdict(known)[key] != value]
    if different:
        raise BenchError(f"bench/results/{wanted.name} was started with another {', '.join(different)}. Go on with the same settings, or pass --name to start a new one.")
    return known


def load(name):
    path = RESULTS / name / "plan.json"
    if not path.exists():
        raise BenchError(f"there is no bench/results/{name}. Run `bench/bench run` first.")
    return Plan(**json.loads(path.read_text()))
