export function render(
  /** @type {string} */ text,
  /** @type {boolean} */ quiet,
) {
  return !quiet ? text.toUpperCase() : text;
}
