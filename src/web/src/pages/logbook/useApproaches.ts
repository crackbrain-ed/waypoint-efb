// The approaches as the core has them: read when the page opens, after a flight ends, and by "Try again".
import { useCallback, useEffect, useRef, useState } from 'react';
import type { ApproachesView } from '../../state.ts';

export function useApproaches(approaches: () => Promise<ApproachesView>, newest: string | undefined) {
  const [flown, setFlown] = useState<ApproachesView | null>(null), [failed, setFailed] = useState<string | null>(null);
  // Only the newest read shows, whichever answers last.
  const turn = useRef(0);
  const read = useCallback(() => {
    const mine = ++turn.current;
    setFailed(null);
    approaches().then((next) => { if (mine === turn.current) setFlown(next); }, (e: Error) => { if (mine === turn.current) setFailed(e.message); });
  }, [approaches]);
  useEffect(() => { read(); return () => { turn.current++; }; }, [read, newest]);
  return { flown, failed, again: read };
}
