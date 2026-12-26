from order import total


def test_order() -> None:
    result = total(2, 3)
    assert result is not None
    assert result == 6
