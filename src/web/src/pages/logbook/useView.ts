// The flights as the core has them, read once for all parts of the Logbook: when it opens and after a flight ends. The part that today's page
// draws gets what is read already, so changing the tab reads nothing.
import { useCallback, useEffect, useRef, useState } from 'react';
import type { InsightsCalls } from '../../book.ts';
import type { Insights } from '../../state.ts';

export interface Reading {
  view: Insights | null;
  /** Why the last read failed. The view before it stays. */
  failed: string | null;
  again: () => void;
  change: (part: Partial<Insights>) => void;
  /** The calls of today's page, from its first one on. */
  calls: () => Partial<InsightsCalls>;
}

export function useView({ insights, saveGoals, mute, unmute }: InsightsCalls, newest: string | undefined): Reading {
  const [view, setView] = useState<Insights | null>(null), [failed, setFailed] = useState<string | null>(null), held = useRef<Insights | null>(null);
  // Only the newest read shows. One that begins in the same moment is the same one: the page and the part in it both see that a flight ended.
  const turn = useRef(0), fresh = useRef<Promise<Insights> | null>(null);
  useEffect(() => () => { turn.current = -1; }, []);
  const read = useCallback((): Promise<Insights> => {
    if (fresh.current) return fresh.current;
    const mine = ++turn.current, asked = insights();
    fresh.current = asked;
    queueMicrotask(() => { fresh.current = null; });
    asked.then((next) => { if (mine === turn.current) { held.current = next; setView(next); setFailed(null); } }, (e: Error) => { if (mine === turn.current) setFailed(e.message); });
    return asked;
  }, [insights]);
  useEffect(() => { void read().catch(() => {}); }, [read, newest]);

  const again = useCallback(() => { setFailed(null); void read().catch(() => {}); }, [read]);
  const change = useCallback((part: Partial<Insights>) => { if (held.current) { held.current = { ...held.current, ...part }; setView(held.current); } }, []);
  const calls = useCallback((): Partial<InsightsCalls> => {
    let first = true;
    const coached = <A extends unknown[]>(call: (...args: A) => ReturnType<InsightsCalls['mute']>) => async (...args: A) => { const coaching = await call(...args); change({ coaching }); return coaching; };
    return {
      insights: () => { const now = first ? held.current : null; first = false; return now ? Promise.resolve(now) : read(); },
      saveGoals: coached(saveGoals), mute: coached(mute), unmute: coached(unmute),
    };
  }, [read, change, saveGoals, mute, unmute]);
  return { view, failed, again, change, calls };
}
