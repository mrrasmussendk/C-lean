/** @typedef {{low: number, high: number}} Range */

export function measure(
  /** @type {number[]} */ values,
  /** @type {Range} */ range,
) {
  range.low = Math.min(...values);
  range.high = Math.max(...values);
}
