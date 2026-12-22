/** @typedef {{name: string}} User */

export function rename(/** @type {User} */ user, /** @type {string} */ name) {
  user.name = name;
  return user;
}
