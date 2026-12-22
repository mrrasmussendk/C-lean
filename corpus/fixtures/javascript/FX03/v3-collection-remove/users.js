export function reset(/** @type {Set<string>} */ seen) {
  seen.clear();
  return seen.size;
}
