// Something a page of the Logbook reads for itself: when it opens, after a flight ends, and by "Check again".
import { useCallback, useEffect, useRef, useState } from 'react';
import { FILE_UNREAD } from '../../phrases.ts';

/** The core has one code for a flights file it can't read, whatever was asked of it. */
export const whyOf = (e: Error & { code?: string }) => (e.code === 'store-unavailable' ? FILE_UNREAD : e.message);

export function useRead<T>(read: () => Promise<T>, newest: string | undefined) {
  const [told, setTold] = useState<T | null>(null), [failed, setFailed] = useState<string | null>(null);
  // Only the newest read shows, whichever answers last.
  const turn = useRef(0);
  const again = useCallback(() => {
    const mine = ++turn.current;
    setFailed(null);
    read().then((next) => { if (mine === turn.current) setTold(() => next); }, (e: Error) => { if (mine === turn.current) setFailed(whyOf(e)); });
  }, [read]);
  useEffect(() => { again(); return () => { turn.current++; }; }, [again, newest]);
  return { told, failed, again };
}
