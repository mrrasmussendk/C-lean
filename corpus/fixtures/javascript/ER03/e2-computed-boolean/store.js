export class Stack {
  #items = [];

  push(item) {
    const before = this.#items.length;
    this.#items = [...this.#items, item].filter((kept) => kept.length > 0);
    return this.#items.length > before;
  }
}
