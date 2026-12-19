// Events for Fly, as the page holds them: read when Fly opens, again every minute and when the airline's lists change.
// A failed read shows nothing and is not repeated until the next change: the events are an extra, never a reason to stop.
import { useEffect, useState } from 'react';
import type { EventsView } from './events.ts';

export const EVENTS_EVERY_MS = 60_000;
export const EVENTS_SOON_MS = 5_000;

export function useEvents(load: (() => Promise<EventsView>) | undefined, wanted: boolean, stamp?: string) {
  const [view, setView] = useState<EventsView | null>(null);
  useEffect(() => {
    if (!wanted || !load) return undefined;
    let live = true;
    let timer: number | undefined;
    const read = () => load().then((v) => {
      if (!live) return;
      setView(v);
      // While the airline's events are read in the background, sooner.
      timer = window.setTimeout(read, v.airline.at === 'reading' ? EVENTS_SOON_MS : EVENTS_EVERY_MS);
    }, () => {});
    void read();
    return () => { live = false; window.clearTimeout(timer); };
  }, [wanted, load, stamp]);
  return view;
}
