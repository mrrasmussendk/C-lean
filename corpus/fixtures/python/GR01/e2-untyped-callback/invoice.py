def final_price(discount, amount: int) -> int:
    return amount - discount(amount)
