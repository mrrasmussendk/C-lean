const PIN_ROWS = [
  [7, 8, 9, 10],
  [4, 5, 6],
  [2, 3],
  [1],
];

export function rowOf(pin) {
  return PIN_ROWS.findIndex((row) => row.some((candidate) => candidate === pin));
}
