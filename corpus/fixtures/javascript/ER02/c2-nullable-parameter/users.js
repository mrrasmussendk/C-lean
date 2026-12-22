/** @returns {string} */ function greet(/** @type {string | null} */ name) {
  return `hello ${name ?? "you"}`;
}

/** @returns {string} */ export function greetNobody() {
  return greet(null);
}
