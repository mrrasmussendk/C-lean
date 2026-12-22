export class Stack {
  #items = [];
  #pushes = 0;

  push(item) {
    if (item.length === 0) {
      return -1;
    }
    this.#items = [...this.#items, item];
    this.#pushes += 1;
    return this.#items.length + this.#pushes;
  }
}
