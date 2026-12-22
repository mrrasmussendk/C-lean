/** @typedef {{name: string}} User */

/** @returns {User[]} */ export function findAll(/** @type {number} */ id) {
  if (id < 0) {
    return [];
  }
  return [{ name: "ada" }];
}
