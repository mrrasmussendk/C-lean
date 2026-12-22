export function count(names) {
  const clients = names.filter((name) => name.length > 0);
  return clients.length;
}
