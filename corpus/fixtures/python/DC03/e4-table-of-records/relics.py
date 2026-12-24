from dataclasses import dataclass


@dataclass(frozen=True)
class Relic:
    chance: float
    runs: int


RELICS = {
    "intact": Relic(0.26, 20),
    "wrecked": Relic(chance=0.14, runs=3),
}


def runs(name: str) -> int:
    return RELICS[name].runs
