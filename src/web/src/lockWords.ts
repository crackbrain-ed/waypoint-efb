// What the lock says, for the page of today and the new one.
/** Up to 120 s in seconds, above that in whole minutes rounded up. */
export const waitWords = (seconds: number) => `Wait ${seconds > 120 ? `${Math.ceil(seconds / 60)} min` : `${seconds} s`}, then try again.`;

export const waits = (n: number, what: string) => `${n} ${what}${n === 1 ? ' is' : 's are'} waiting`;
