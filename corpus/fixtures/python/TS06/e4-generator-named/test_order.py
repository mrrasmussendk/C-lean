import random

from order import total


def test_order() -> None:
    pick = random.choice
    assert pick is random.choice and total(2, 3) == 6
