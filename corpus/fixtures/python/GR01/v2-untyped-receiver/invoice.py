def invoice_total(invoice) -> int:
    return invoice.subtotal() + invoice.tax
