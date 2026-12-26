from unittest.mock import Mock

from order import notify


def test_order() -> None:
    send = Mock()
    notify(send, "hi")
    assert send.call_count == 1
