export function render(/** @type {string} */ text, /** @type {number} */ count) {
  if (count > 3) {
    return text.repeat(count);
  }
  return text;
}
