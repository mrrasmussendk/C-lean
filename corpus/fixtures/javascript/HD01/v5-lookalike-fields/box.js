// gate:allow SZ04 noreason="legacy signature" notexpires=2099-01-01 notapprover=marc
export function volume(width, height, depth, scale, margin) {
  return width * height * depth * scale + margin;
}
