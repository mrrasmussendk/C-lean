export class Range {
  low = 0;
  high = 0;

  measure(/** @type {number[]} */ values) {
    this.low = Math.min(...values);
    this.high = Math.max(...values);
  }
}
