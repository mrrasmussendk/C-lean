export function withGuest(/** @type {string[]} */ names) {
  names.push("guest");
  return names.length;
}
