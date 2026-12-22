export class Guests {
  #names = [];

  add(/** @type {string} */ name) {
    this.#names = [...this.#names, name];
  }

  count() {
    return this.#names.length;
  }
}

export function invite(/** @type {Guests} */ guests, /** @type {string} */ name) {
  guests.add(name);
  return guests.count();
}
