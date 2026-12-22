export function left(items, factor) {
  let total = 0;
  const limit = 10;
  for (const item of items) {
    total += scale(item, factor);
  }
  while (total > limit) {
    total -= 1;
  }
  const label = "sum";
  report(label, total);
  return total + limit;
}

export function right(values, ratio) {
  let sum = 0;
  const cap = 10;
  for (const value of values) {
    sum += zoom(value, ratio);
  }
  while (sum > cap) {
    sum -= 1;
  }
  const title = "sum";
  emit(title, sum);
  return sum + cap;
}
