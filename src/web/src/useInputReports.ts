import { useEffect } from 'react';

export const REPORT_EVERY_MS = 15_000;

/**
 * Tells the core the pilot is here: a touch, a key or the wheel, at most once in 15 s and never from a timer. The lock
 * can therefore come up to 15 s early, never late. Mouse movement does not count.
 */
export function useInputReports(active: boolean, report: () => void) {
  useEffect(() => {
    if (!active) return;
    let last = -Infinity;
    const heard = () => {
      const now = Date.now();
      if (now - last < REPORT_EVERY_MS) return;
      last = now;
      report();
    };
    const events = ['pointerdown', 'wheel', 'keydown'] as const;
    for (const name of events) document.addEventListener(name, heard, true);
    return () => { for (const name of events) document.removeEventListener(name, heard, true); };
  }, [active, report]);
}
