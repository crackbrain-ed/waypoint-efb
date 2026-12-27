// Something a page of the Logbook reads for itself: when it opens, after a flight ends, and by "Try again".
import { useCallback, useEffect, useRef, useState } from 'react';

export function useRead<T>(read: () => Promise<T>, newest: string | undefined) {
  const [told, setTold] = useState<T | null>(null), [failed, setFailed] = useState<string | null>(null);
  // Only the newest read shows, whichever answers last.
  const turn = useRef(0);
  const again = useCallback(() => {
    const mine = ++turn.current;
    setFailed(null);
    read().then((next) => { if (mine === turn.current) setTold(() => next); }, (e: Error) => { if (mine === turn.current) setFailed(e.message); });
  }, [read]);
  useEffect(() => { again(); return () => { turn.current++; }; }, [again, newest]);
  return { told, failed, again };
}
