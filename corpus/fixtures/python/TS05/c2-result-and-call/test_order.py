from unittest.mock import Mock

from order import notify


def test_order() -> None:
    send = Mock()
    assert notify(send, "hi") == "HI"
    send.assert_called_with("hi")
