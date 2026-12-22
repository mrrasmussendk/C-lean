export function render(
  /** @type {string} */ text,
  /** @type {boolean} */ force,
  /** @type {number} */ count,
) {
  if (force && count > 0) {
    return text.repeat(count);
  }
  return text;
}
