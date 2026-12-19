// PINs for tests are made fresh each run; none is written into the repository.
export const newPin = (digits = 8): string => {
  const bytes = crypto.getRandomValues(new Uint8Array(digits));
  return Array.from(bytes, (b) => String(b % 10)).join('');
};

/** A PIN of the same length that always differs from every one given. */
export const differentPin = (...used: string[]): string => {
  let pin: string;
  do pin = newPin(); while (used.includes(pin));
  return pin;
};
