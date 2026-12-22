export function step(values, index) {
  if (index === -1) return 0;
  return values[0] + values[index + 1] - 1;
}
