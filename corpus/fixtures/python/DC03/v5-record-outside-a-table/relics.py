from dataclasses import dataclass


@dataclass(frozen=True)
class Relic:
    chance: float
    runs: int


INTACT = Relic(
    0.26,
    20,
)


def runs() -> int:
    return INTACT.runs
