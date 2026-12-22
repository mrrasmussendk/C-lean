import { Notifier } from "./notifier";

export class EmailNotifier extends Notifier {
  sent = [];

  send(/** @type {string} */ message) {
    this.sent = [...this.sent, message];
  }
}
