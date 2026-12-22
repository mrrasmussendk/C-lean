export function total(prices) {
  let sum = 0;
  // sum = sum + prices.length;
  for (const price of prices) sum += price;
  return sum;
}
