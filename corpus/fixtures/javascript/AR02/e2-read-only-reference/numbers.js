export function allPositive(/** @type {readonly number[]} */ values) {
  return values.every((value) => value > 0);
}
