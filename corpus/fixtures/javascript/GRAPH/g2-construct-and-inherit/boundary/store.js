export class Store {}

export class MemoryStore extends Store {
  values = [];

  save(/** @type {string} */ value) {
    this.values = [...this.values, value];
  }
}
