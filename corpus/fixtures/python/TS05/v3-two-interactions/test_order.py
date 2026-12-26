from unittest.mock import Mock

from order import notify


def test_order() -> None:
    send = Mock()
    notify(send, "hi")
    send.assert_called_once()
    send.assert_called_with("hi")
