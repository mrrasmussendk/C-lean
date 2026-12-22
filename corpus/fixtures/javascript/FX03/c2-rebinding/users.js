export function withGuest(/** @type {string[]} */ names) {
  names = names.filter((name) => name.length > 0);
  return names;
}
