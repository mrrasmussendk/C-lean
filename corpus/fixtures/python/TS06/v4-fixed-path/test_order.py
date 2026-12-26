from pathlib import Path

from order import total


def test_order() -> None:
    Path("out.txt").write_text("x")
    assert total(2, 3) == 6
