export function volume(width, height, depth, ...scales) {
  return scales.reduce((total, scale) => total * scale, width * height * depth);
}
