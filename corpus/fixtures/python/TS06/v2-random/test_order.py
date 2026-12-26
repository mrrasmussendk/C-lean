import random

from order import total


def test_order() -> None:
    count = random.randint(1, 9)
    assert total(1, count) == count
