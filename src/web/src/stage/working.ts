// How long a step has been at work, from the core's own times: the snapshot's now, never the clock of this device.

/** "0:42", "1:05". Null where it is not known, and for a step that begins just now. */
export function workedFor(since: string | null | undefined, now: string): string | null {
  const seconds = since ? Math.floor((Date.parse(now) - Date.parse(since)) / 1000) : NaN;
  return seconds > 0 ? `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}` : null;
}

export const LONGER = 'Taking longer than usual.';
/** Only by the core's own limit for the step. */
export const isSlow = (since: string | null | undefined, now: string, slowAfter: number | null | undefined): boolean =>
  !!since && slowAfter != null && Date.parse(now) - Date.parse(since) > slowAfter * 1000;
