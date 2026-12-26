from order import total


def test_order() -> None:
    assert total(2, 3) == 6
