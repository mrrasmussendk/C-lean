export function render(
  /** @type {string} */ text,
  /** @type {boolean} */ upper,
) {
  if (upper) {
    return text.toUpperCase();
  }
  return text;
}
