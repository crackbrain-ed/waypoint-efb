/** The same rule as the core's: the number the pilot signs in to VATSIM with. */
export const isVatsimId = (typed: string) => /^[0-9]{1,10}$/.test(typed.trim());

export const BAD_VATSIM_ID = 'Digits only: the number you sign in to VATSIM with.';
