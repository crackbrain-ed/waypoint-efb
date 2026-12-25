// An answer of the core that one group of Settings shows: read when the page opens and read again when the group says so. Only the newest
// counts: a reading that comes back after a press must not undo it.
import { useCallback, useEffect, useRef, useState } from 'react';
import type { Outcome } from '../../wire/actions.ts';
import type { Held } from './useHeld.ts';

export interface Answered<T> {
  view: T | null;
  /** Why the last reading failed. */
  why: string | null;
  read: () => void;
  /** A press of a row. What it answers is shown; after a refusal the core is asked how it stands. */
  change: (key: string, going: () => Promise<Outcome<T>>) => Promise<Outcome<T>>;
}

/** The line the pilot can act on stands after what the core said. */
export const withFix = <T,>(out: Outcome<T>): Outcome<T> => (out.end === 'refused' && out.fix ? { ...out, says: `${out.says} ${out.fix}` } : out);

/** `ask`: the reading, with a number of its own. Null where nothing may be asked. */
export function useAnswer<T>(ask: ((turn: number) => Promise<Outcome<T>>) | null, run: Held['run']): Answered<T> {
  const [view, setView] = useState<T | null>(null), [why, setWhy] = useState<string | null>(null);
  const turn = useRef(0), pressing = useRef(false), gone = useRef(false), now = useRef(ask), may = ask !== null;
  now.current = ask;
  useEffect(() => {
    gone.current = false;
    return () => { gone.current = true; };
  }, []);
  const read = useCallback(() => {
    if (!now.current || pressing.current) return;
    const mine = ++turn.current;
    void now.current(mine).then((out) => {
      if (gone.current || turn.current !== mine) return;
      if (out.end === 'done') { setView(out.answer); setWhy(null); } else if (out.end === 'refused') setWhy(out.says);
    });
  }, []);
  useEffect(() => { if (may) read(); }, [may, read]);
  const change = async (key: string, going: () => Promise<Outcome<T>>) => {
    if (pressing.current) return { end: 'dropped' } as const;
    pressing.current = true;
    turn.current++;
    const sent = going().then(withFix);
    await run(key, sent);
    pressing.current = false;
    const out = await sent;
    if (gone.current) return out;
    if (out.end === 'done') setView(out.answer); else read();
    return out;
  };
  return { view, why, read, change };
}
