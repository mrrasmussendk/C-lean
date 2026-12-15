class Invoice:
    tax: int

    def subtotal(self) -> int:
        return 0


def invoice_total(invoice: Invoice) -> int:
    return invoice.subtotal() + invoice.tax
