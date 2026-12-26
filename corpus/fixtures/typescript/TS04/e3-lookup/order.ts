export function total(price: number, count: number): number {
  return price * count;
}

export function notify(send: (text: string) => void, text: string): string {
  send(text);
  return text.toUpperCase();
}
