let issued = 0;

export function next() {
  issued = issued + 1;
  return issued;
}
