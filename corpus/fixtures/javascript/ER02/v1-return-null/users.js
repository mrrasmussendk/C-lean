/** @typedef {{name: string}} User */

/** @returns {User} */ export function find(/** @type {number} */ id) {
  if (id < 0) {
    return null;
  }
  return { name: "ada" };
}
