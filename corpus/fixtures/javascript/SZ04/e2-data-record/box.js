/** @typedef {{width: number, height: number, depth: number, scale: number, margin: number, padding: number}} Dimensions */

export function volume(box) {
  return box.width * box.height * box.depth * box.scale + box.margin + box.padding;
}
