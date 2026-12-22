let issued = 0;

export function issue() {
  issued += 1;
}

export function count() {
  return issued;
}
