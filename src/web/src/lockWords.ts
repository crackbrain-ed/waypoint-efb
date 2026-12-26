// What the lock says.
/** Up to 120 s in seconds, above that in whole minutes rounded up. */
export const waitWords = (seconds: number) => `Wait ${seconds > 120 ? `${Math.ceil(seconds / 60)} min` : `${seconds} s`}, then try again.`;

/** The way on without the PIN. On a phone or tablet only where it is: whoever holds the device may be a stranger. */
export const forgot = { pc: "Forgot it? Choose Remove PIN at wayPoint's icon in the Windows tray.", device: 'Forgot it? Look on the PC.' };

export const waits = (n: number, what: string) => `${n} ${what}${n === 1 ? ' is' : 's are'} waiting`;
