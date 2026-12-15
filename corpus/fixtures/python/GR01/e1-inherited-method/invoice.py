class Document:
    def total(self) -> int:
        return 0


class Invoice(Document):
    pass


def invoice_total(invoice: Invoice) -> int:
    return invoice.total()
