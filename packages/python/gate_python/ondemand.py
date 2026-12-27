"""A read-only table whose entries are worked out when they are first asked for."""

from dataclasses import dataclass
from functools import cache
from typing import Callable, Iterable, Iterator, Mapping, TypeVar

Entry = TypeVar("Entry")


@dataclass(frozen=True)
class OnDemand(Mapping[str, Entry]):
    """The keys are known from the start. A check of one file asks for few of them."""

    keys_known: frozenset[str]
    entry: Callable[[str], Entry]

    def __getitem__(self, key: str) -> Entry:
        if key not in self.keys_known:
            raise KeyError(key)
        return self.entry(key)

    def __iter__(self) -> Iterator[str]:
        return iter(self.keys_known)

    def __len__(self) -> int:
        return len(self.keys_known)


def table(keys: Iterable[str], entry: Callable[[str], Entry]) -> OnDemand[Entry]:
    return OnDemand(frozenset(keys), cache(entry))
