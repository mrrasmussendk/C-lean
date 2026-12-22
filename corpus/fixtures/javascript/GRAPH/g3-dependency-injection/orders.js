import { Notifier } from "./notifier";

export class OrderService {
  #notifier;

  constructor(/** @type {Notifier} */ notifier) {
    this.#notifier = notifier;
  }

  place(/** @type {string} */ order) {
    this.#notifier.send(order);
  }
}
