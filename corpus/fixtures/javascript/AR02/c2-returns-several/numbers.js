export function range(/** @type {number[]} */ values) {
  return [Math.min(...values), Math.max(...values)];
}
