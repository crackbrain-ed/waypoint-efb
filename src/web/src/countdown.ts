// The progress ring of a countdown wayPoint runs before it acts by itself.

/** wayPoint's countdowns before it acts by itself run 10 s (VPilotHandling.Countdown). */
export const COUNTDOWN_SECONDS = 10;

/** Where a countdown seen part-way stands: the ring starts that far in, so a page opened late shows the same ring. */
export function ringStart(secondsLeft: number, total = COUNTDOWN_SECONDS): { total: number; delay: number; remaining: number } {
  const whole = Math.max(total, secondsLeft, 1);
  const left = Math.min(Math.max(secondsLeft, 0), whole);
  return { total: whole, delay: -(whole - left), remaining: left / whole };
}
