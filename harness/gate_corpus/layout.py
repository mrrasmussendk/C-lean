"""Where things are in the repository. Pure path arithmetic."""

import re
from dataclasses import dataclass
from pathlib import Path

from gate_corpus.model import Case


def path_segment(value: str) -> str:
    if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9._-]*", value):
        raise ValueError(f"invalid corpus path component {value!r}")
    return value


@dataclass(frozen=True)
class Layout:
    repository: Path
    language: str

    def __post_init__(self) -> None:
        path_segment(self.language)

    @property
    def cases(self) -> Path:
        return self.repository / "corpus" / "cases"

    @property
    def defaults(self) -> Path:
        return self.repository / "corpus" / "defaults"

    @property
    def package(self) -> Path:
        return self.repository / "packages" / self.language

    @property
    def command(self) -> Path:
        return self.package / "bin" / f"gate-{self.language}"

    @property
    def rules(self) -> Path:
        return self.repository / "spec" / "rules.yaml"

    def fixture(self, case: Case) -> Path:
        root = self.repository / "corpus" / "fixtures" / self.language
        return root / path_segment(case.suite) / path_segment(case.case_id)
