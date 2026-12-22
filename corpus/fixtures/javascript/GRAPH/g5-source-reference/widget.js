export class Widget {
  size = 1;
}

export function label() {
  /** @type {Array<typeof Widget>} */
  const known = [];
  return `widgets: ${known.length}`;
}
