// gate:allow SZ04 reason="legacy signature" expires=2099-01-01 approver=marc
export function volume(width, height, depth, scale, margin) {
  return width * height * depth * scale + margin;
}
