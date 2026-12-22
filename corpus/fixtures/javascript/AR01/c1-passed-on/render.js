export class Renderer {
  #verbose = false;

  configure(/** @type {boolean} */ verbose) {
    this.#verbose = verbose;
    return describe(this.#verbose, verbose);
  }
}

function describe(/** @type {boolean} */ stored, /** @type {boolean} */ given) {
  return `${stored}/${given}`;
}
