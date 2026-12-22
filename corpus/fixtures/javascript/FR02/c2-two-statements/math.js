function sum(a, b) {
  return a + b;
}

export function add(a, b) {
  if (a < 0) throw new Error("a must not be negative");
  return sum(a, b);
}
