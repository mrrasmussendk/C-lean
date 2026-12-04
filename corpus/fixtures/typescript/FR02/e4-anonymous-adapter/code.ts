export function offset(amount: number): (value: number) => number {
  return value => add(value, amount);
}
function add(value: number, amount: number): number {
  return value + amount;
}
