from typing import Callable


def offset(amount: int) -> Callable[[int], int]:
    return lambda value: add(value, amount)


def add(value: int, amount: int) -> int:
    return value + amount
