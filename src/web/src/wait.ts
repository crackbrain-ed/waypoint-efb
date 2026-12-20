// A service may not be asked now: what the core says of it, and until when. The sentence is always the core's (OutsideHold.Words).
import { useEffect, useState } from 'react';
import { CoreError } from './answer.ts';

/** `until` is by this page's own clock. */
export interface Wait { words: string; until: number }

const after = (words: string, seconds: number): Wait => ({ words, until: Date.now() + seconds * 1000 });

/** The core refused the press because it came too early; null for every other refusal. */
export const tooEarly = (e: unknown): Wait | null => (e instanceof CoreError && e.code === 'too-early' ? after(e.message, e.waitSeconds) : null);

/** The limit a view carries, timed from when the view came. */
export const limitOf = (v: { limit?: string | null; limitSeconds?: number | null } | null | undefined): Wait | null =>
  (v?.limit && v.limitSeconds != null ? after(v.limit, v.limitSeconds) : null);

/** The sentence for as long as it holds, of the first of them that does: then null by itself, and nothing is read for it. */
export function useWait(...waits: (Wait | null | undefined)[]): string | null {
  const [, over] = useState(0);
  const now = waits.find((w) => w && w.until > Date.now()) ?? null;
  useEffect(() => {
    if (!now) return undefined;
    const timer = window.setTimeout(() => over((n) => n + 1), Math.max(0, now.until - Date.now()) + 20);
    return () => window.clearTimeout(timer);
  });
  return now?.words ?? null;
}
