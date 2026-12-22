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
  // start from nothing
  let total = 0;

  const limit = 10; // the cap
  for (const item of items) { total += scale(item, factor); }

  /* bring it under the cap */
  while (total > limit)
 {
    total -= 1;
  }
  const label =
    "sum";
  report(
    label,
    total,
);
  return total + limit;
}
