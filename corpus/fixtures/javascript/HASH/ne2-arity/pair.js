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

export function right(items, factor) {
  let total = 0;
  const limit = 10;
  for (const item of items) {
    total += scale(item, factor);
  }
  while (total > limit) {
    total -= 1;
  }
  const label = "sum";
  report(label, total, limit);
  return total + limit;
}
