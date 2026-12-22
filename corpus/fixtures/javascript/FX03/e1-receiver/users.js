export class Guests {
  #names = [];

  add(/** @type {string} */ name) {
    this.#names.push(name);
  }

  count() {
    return this.#names.length;
  }
}
