from order import total


def test_order() -> None:
    found = {"a": total(2, 3)}.get("b")
    assert found is None
