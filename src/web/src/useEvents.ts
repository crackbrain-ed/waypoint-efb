// Events for Fly, as the page holds them: asked of wayPoint when Fly opens, again every minute and when the airline's lists
// change. A failed load is said and asked again a minute later; what was held stays. When VATSIM or vAMSYS is read is the core's
// to decide, however often the page asks.
import { useCallback, useEffect, useState } from 'react';
import type { EventsView } from './events.ts';

export const EVENTS_EVERY_MS = 60_000;
export const EVENTS_SOON_MS = 5_000;

export function useEvents(load: (() => Promise<EventsView>) | undefined, wanted: boolean, stamp?: string) {
  const [view, setView] = useState<EventsView | null>(null);
  const [failed, setFailed] = useState(false);
  const [asked, setAsked] = useState(0);
  useEffect(() => {
    if (!wanted || !load) return undefined;
    let live = true;
    let timer: number | undefined;
    const read = () => load().then((v) => {
      if (!live) return;
      setView(v);
      setFailed(false);
      // While the airline's events are read in the background, sooner.
      timer = window.setTimeout(read, v.airline.at === 'reading' ? EVENTS_SOON_MS : EVENTS_EVERY_MS);
    }, () => {
      if (!live) return;
      setFailed(true);
      timer = window.setTimeout(read, EVENTS_EVERY_MS);
    });
    void read();
    return () => { live = false; window.clearTimeout(timer); };
  }, [wanted, load, stamp, asked]);
  const again = useCallback(() => setAsked((n) => n + 1), []);
  return { view, failed, again };
}
