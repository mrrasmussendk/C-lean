function blend(a, b, c, d, weight) {
  return (a + b + c + d) * weight;
}

export function mix(a, b, c, d, label) {
  return blend(a, b, c, d, 1);
}
