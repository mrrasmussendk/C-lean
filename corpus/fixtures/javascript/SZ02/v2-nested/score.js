export function score(a, b, c, n) {
  let total = 0;
  if (a) total += 1;
  for (let i = 0; i < n; i++) {
    if (a) {
      for (let j = 0; j < n; j++) {
        if (b) {
          while (total < n) {
            total += 1;
          }
        }
      }
    }
  }
  return total;
}
