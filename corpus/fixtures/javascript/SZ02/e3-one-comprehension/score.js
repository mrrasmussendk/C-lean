export function score(cells, n) {
  const picked = [];
  for (const cell of cells) {
    if (cell > n) picked.push(cell);
  }
  return picked;
}
