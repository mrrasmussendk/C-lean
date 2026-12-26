def total(price: int, count: int) -> int:
    return price * count


def notify(send: object, text: str) -> str:
    send(text)
    return text.upper()
