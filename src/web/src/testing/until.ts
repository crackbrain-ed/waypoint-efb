// Waiting in a test: for a state, never for a time or a number of turns.
const LIMIT = 60_000, now = performance.now.bind(performance);

/** One turn: every answer that is there already has been taken after it. A timer of 0 ms would take 15 ms on Windows. */
export const turn = () => new Promise<void>((ok) => { setImmediate(ok); });

/** Waits until `there` holds. Its own words are in the error, so that the test tells what never came. */
export async function until(there: () => unknown, by: () => Promise<void> = turn): Promise<void> {
  for (const end = now() + LIMIT; !there();) {
    if (now() > end) throw new Error(`waited ${LIMIT / 1000} s for ${there}`);
    await by();
  }
}
