function double(price) {
  return price + price;
}

export function doubled(prices) {
  return prices.map(double);
}
