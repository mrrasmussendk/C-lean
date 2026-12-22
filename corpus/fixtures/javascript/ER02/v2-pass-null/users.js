/** @returns {string} */ function greet(/** @type {string} */ name) {
  return `hello ${name}`;
}

/** @returns {string} */ export function greetNobody() {
  return greet(
    null,
  );
}
