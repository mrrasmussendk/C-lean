export function total(price, count) {
  return price * count;
}

export function notify(send, text) {
  send(text);
  return text.toUpperCase();
}
