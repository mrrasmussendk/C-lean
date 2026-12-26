import time

from order import total


def test_order() -> None:
    time.sleep(1)
    assert total(2, 3) == 6
