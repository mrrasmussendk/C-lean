/** @typedef {{value: number}} Parsed */

export function readNumber(
  /** @type {string} */ text,
  /** @type {Parsed} */ parsed,
) {
  const value = Number(text);
  if (Number.isNaN(value)) {
    return false;
  }
  parsed.value = value;
  return true;
}
