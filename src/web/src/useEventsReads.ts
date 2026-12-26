// The events as Fly and the page of the events hold them, with the presses that read them again: what the core holds, why the last press on
// either source read nothing, and until when none reads.
import { useState } from 'react';
import type { ListCalls } from './answer.ts';
import { useEvents } from './useEvents.ts';
import { tooEarly, useWait, type Wait } from './wait.ts';

export function useEventsReads(calls: Pick<ListCalls, 'events' | 'readEvents' | 'readNetworkEvents'>, stamp?: string) {
  const { view, limited, failed, retrying, again } = useEvents(calls.events, true, stamp);
  // Why the last press on either source read nothing, and whether the network's is under way.
  const [refused, setRefused] = useState<{ airline: string | null; network: string | null }>({ airline: null, network: null });
  const [networkReading, setNetworkReading] = useState(false);
  const [early, setEarly] = useState<{ airline: Wait | null; network: Wait | null }>({ airline: null, network: null });
  const refuse = (of: 'airline' | 'network', e: Error | null) => {
    const wait = tooEarly(e);
    if (wait) setEarly((now) => ({ ...now, [of]: wait }));
    setRefused((now) => ({ ...now, [of]: wait ? null : e?.message ?? null }));
  };
  const readAirline = (once: boolean) => {
    refuse('airline', null);
    // Read because the events were opened: where the reading stands says enough.
    calls.readEvents?.(once).catch((e: Error) => { if (once) refuse('airline', e); }).then(again);
  };
  const readNetwork = () => {
    if (networkReading) return;
    refuse('network', null);
    setNetworkReading(true);
    calls.readNetworkEvents?.().catch((e: Error) => refuse('network', e)).then(() => {
      setNetworkReading(false);
      again();
    });
  };
  const waits = { airline: useWait(early.airline, limited), network: useWait(early.network) };
  return { view, failed, retrying, again, refused, refuse, waits, networkReading, readNetwork, readAirline };
}
