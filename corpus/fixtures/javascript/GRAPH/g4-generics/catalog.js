export class Item { name; }

/** @returns {Map<string, Item>} */
export function byName(/** @type {Array<Item>} */ items) {
  return new Map(items.map((item) => [item.name, item]));
}
