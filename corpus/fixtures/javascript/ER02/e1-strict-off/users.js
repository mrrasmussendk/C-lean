/** @typedef {{name: string}} User */

/** @returns {User} */ export function first(/** @type {User[]} */ users) {
  return users[0];
}
