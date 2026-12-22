export function parseNumber(/** @type {string} */ text) {
  const value = Number(text);
  return Number.isNaN(value) ? undefined : value;
}
