from pathlib import Path

from order import total


def test_order(tmp_path: Path) -> None:
    path = tmp_path / "out.txt"
    path.write_text("x")
    assert total(2, 3) == 6
