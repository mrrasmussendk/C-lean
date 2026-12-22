/** @typedef {{name: string}} City */

/** @typedef {{city: City}} Address */

/** @typedef {{address: Address}} Customer */

/** @typedef {{customer: Customer}} Order */

export function cityOf(/** @type {Order} */ order) {
  return order.customer.address.city.name.trim();
}
