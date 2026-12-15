class Invoice:
    def subtotal(self) -> int:
        return 0


def invoice_total(invoice: Invoice) -> int:
    return invoice.total()
