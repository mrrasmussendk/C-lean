export function collectEven(
  /** @type {number[]} */ values,
  /** @type {number[]} */ found,
) {
  for (const value of values) {
    if (value % 2 === 0) {
      found.push(value);
    }
  }
}
