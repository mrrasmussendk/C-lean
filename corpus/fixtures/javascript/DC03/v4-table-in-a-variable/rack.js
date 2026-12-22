export function rowOf(pin) {
  const rows = [
    [
      7,
      8,
      9,
    ],
    [1, 0],
  ];
  return rows.findIndex((row) => row.includes(pin));
}
