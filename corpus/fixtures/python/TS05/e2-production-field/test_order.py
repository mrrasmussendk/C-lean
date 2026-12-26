from order import total


def test_order() -> None:
    call_count = total(1, 2)
    assert call_count == 2
