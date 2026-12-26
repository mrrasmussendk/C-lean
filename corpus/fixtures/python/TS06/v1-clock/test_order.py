import time

from order import total


def test_order() -> None:
    now = time.time()
    assert total(int(now), 1) == int(now)
