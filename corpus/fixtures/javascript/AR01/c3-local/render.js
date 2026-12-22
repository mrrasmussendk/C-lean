export function render(/** @type {string} */ text) {
  const upper = text.startsWith("!");
  if (upper) {
    return text.toUpperCase();
  }
  return text;
}
