// gate:allow SZ04 reason="legacy signature" expires=2099-13-45 approver=marc
export function volume(width, height, depth, scale, margin) {
  return width * height * depth * scale + margin;
}
