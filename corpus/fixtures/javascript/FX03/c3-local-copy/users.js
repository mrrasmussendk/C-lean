export function sorted(/** @type {string[]} */ names) {
  const copy = [...names];
  copy.sort();
  copy.push("guest");
  return copy;
}
