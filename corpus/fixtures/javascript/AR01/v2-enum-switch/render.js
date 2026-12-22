/** @enum {number} */
export const Mode = {
  Plain: 0, Loud: 1,
};

export function render(
  /** @type {string} */ text,
  /** @type {Mode} */ mode,
) {
  switch (mode) {
    case Mode.Loud:
      return text.toUpperCase();
    default:
      return text;
  }
}
