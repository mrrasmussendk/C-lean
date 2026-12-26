import re

from order import total


def test_order() -> None:
    assert re.search("6", str(total(2, 3))) is not None
