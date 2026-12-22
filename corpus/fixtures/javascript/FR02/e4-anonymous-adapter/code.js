export function offset(amount) {
  return value => add(value, amount);
}
function add(value, amount) {
  return value + amount;
}
