// gate:allow SZ04
export function volume(width, height, depth, scale, margin) {
  return width * height * depth * scale + margin;
}
