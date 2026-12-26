from order import notify


def test_order() -> None:
    sent = []
    notify(sent.append, "hi")
    assert sent == ["hi"]
