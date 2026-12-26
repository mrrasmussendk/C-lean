from datetime import datetime

from order import total


def test_order() -> None:
    now = datetime(2026, 1, 2)
    assert total(now.day, 1) == 2
