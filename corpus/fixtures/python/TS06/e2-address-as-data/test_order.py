from order import notify


def test_order() -> None:
    assert notify(len, "https://example.org/a") == "HTTPS://EXAMPLE.ORG/A"
