export function add(a, b) {
  return a + b;
}

export function parse(text) {
  if (text.length === 0) throw new Error("empty");
  return Number(text);
}
