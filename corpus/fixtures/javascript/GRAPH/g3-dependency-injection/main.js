import { EmailNotifier } from "./email";
import { OrderService } from "./orders";

/** @returns {OrderService} */
export function compose() {
  return new OrderService(new EmailNotifier());
}
