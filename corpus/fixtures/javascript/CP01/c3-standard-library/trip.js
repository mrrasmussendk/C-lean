export function slug(/** @type {string} */ title) {
  return title.trim().toLowerCase().split(" ").filter((word) => word.length > 0).join("-");
}
