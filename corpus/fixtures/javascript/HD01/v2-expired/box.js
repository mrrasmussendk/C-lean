// gate:allow SZ04 reason="legacy signature" expires=2025-06-30 approver=marc
export function volume(width, height, depth, scale, margin) {
  return width * height * depth * scale + margin;
}
