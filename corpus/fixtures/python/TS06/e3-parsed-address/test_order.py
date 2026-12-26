from urllib.parse import urlparse

from order import notify


def test_order() -> None:
    host = urlparse("https://example.org/a").netloc
    assert notify(len, host) == "EXAMPLE.ORG"
