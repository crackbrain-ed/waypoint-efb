// What the page of the events holds: the reads, the airport that is chosen, and what each press does. stage/events.ts says it in words.
import { useContext, useEffect, useMemo, useRef, useState } from 'react';
import { PlacesContext } from '../../places.ts';
import { servedAirports } from '../../events.ts';
import { screenStage } from '../../flightScreen.ts';
import { SITE } from '../../oldNames.ts';
import { airlineOff as eventsOff, eventsPage, flightNow, goesTo, loading, readerOf, type EventsLink, type EventsRow } from '../../stage/events.ts';
import { answered, done, noStart, StartContext } from '../../startView.ts';
import type { AirlineLists } from '../../state.ts';
import { useEventsReads } from '../../useEventsReads.ts';
import { accountsOf } from '../../useFly.ts';
import { useInfo } from '../logbook/useNames.ts';
import { useOutside } from '../outside.tsx';
import type { PageProps } from '../registry.ts';

/** What the core holds of the airline's flights, for the airports it serves. Nothing is read at the airline for it. */
function useHeld(look: () => Promise<AirlineLists>, wanted: boolean, stamp: string | undefined): AirlineLists | null {
  const [held, setHeld] = useState<AirlineLists | null>(null), now = useRef(look);
  now.current = look;
  useEffect(() => {
    if (!wanted) return undefined;
    let gone = false;
    now.current().then((v) => { if (!gone) setHeld(v); }, () => {});
    return () => { gone = true; };
  }, [wanted, stamp]);
  return wanted ? held : null;
}

/** All the page draws and does. */
export function useEventsPage({ told, lost, actions, still }: Pick<PageProps, 'told' | 'lost' | 'actions' | 'still'>) {
  const { draft, reads, events: across } = useContext(StartContext) ?? noStart, go = useContext(PlacesContext), press = actions.press, outside = useOutside(actions), infoOf = useInfo();
  const calls = useMemo(() => ({
    events: reads.events, readEvents: (again: boolean) => answered<unknown>(press('fly.events.read.airline', { again }), async () => undefined), readNetworkEvents: () => answered<unknown>(press('fly.events.read.network'), async () => undefined),
  }), [press, reads.events]);
  const lists = told.lists, has = accountsOf(told.setup), connected = has.airline, { offer, flightOpen, may, signedIn, airline: listed } = readerOf(told, connected, !!lists);
  const held = useHeld(reads.view, may, lists?.version), from = useEventsReads(calls, lists?.version), { view } = from;
  const off = !!view && eventsOff(told, view);
  // As the page opens, and once the pilot has signed in: the core reads only where it holds none, or old ones. Never during a flight.
  const asked = useRef<string | null>(null), ask = may && !flightOpen && !lost && !!view && !off ? `${signedIn}` : null;
  useEffect(() => {
    if (ask === null || asked.current === ask) return;
    // Signed out is kept as well: the next sign-in reads again.
    const first = asked.current === null;
    asked.current = ask;
    if (first || signedIn) from.readAirline(false);
  });

  const [all, setAll] = useState(false), [turned, setTurned] = useState(0), picture = useRef<HTMLElement>(null), airline = held?.airline?.name ?? listed;
  const flight = flightOpen ? flightNow(told, screenStage(told)) : across?.flight ?? null, home = held?.open?.listCode ?? held?.from ?? null;
  const served = servedAirports(held?.flights ?? [], home, offer?.flown ?? [], offer?.plan ?? null);
  const now = view && eventsPage({
    s: told, view, flight, served, airline, connected, reads: may, flightOpen, signedIn, refused: from.refused, waits: from.waits, networkReading: from.networkReading, notices: held?.notices, all, picked: across?.airport ?? null, infoOf, silent: lost || from.failed || from.retrying,
  });
  // What is drawn stays the same until something of it changes: a snapshot comes every second.
  const kept = useRef(now), key = JSON.stringify(now), was = useRef(key);
  if (was.current !== key) { kept.current = now; was.current = key; }
  const page = kept.current;
  const show = (code: string) => across?.show(code);
  // Beside a long list, and under it on a phone, the globe may be out of sight.
  const pick = (code: string) => { show(code); setTurned(turned + 1); picture.current?.scrollIntoView?.({ block: 'nearest', behavior: still ? 'auto' : 'smooth' }); };
  const refused = (e: Error) => from.refuse('airline', e);
  const presses: Record<EventsLink['does'], (link: EventsLink) => void> = {
    connect: ({ plugin }) => go('settings', { plugin }), plugin: ({ plugin }) => go('settings', { plugin, switched: true }), flows: () => go('flows'), read: () => from.readAirline(true), again: () => from.readAirline(true), network: from.readNetwork, load: from.again,
    signIn: () => { done(press('fly.signIn', { site: SITE.airline })).catch(refused); }, open: () => { done(press('fly.airline.open')).catch(refused); }, window: () => { done(press('fly.lists.show')).catch(refused); }, notices: () => { done(press('fly.notices')).catch(refused); },
  };
  const onPress = (link: EventsLink) => presses[link.does](link), onOpen = (row: EventsRow) => void outside('evt.site', { page: row.page });
  return {
    page, all, picked: across?.airport ?? null, turned, picture, said: !page || from.failed || from.retrying ? loading(from.failed) : null,
    // The airport "Flights to" is offered for.
    flights: page?.globe && goesTo(told, has, draft.scenario ?? told.setup.featured, held) ? page.globe.value : null, show, pick, onOpen, onPress, onWhose: setAll, back: () => across?.back(), fly: (code: string) => across?.fly(code),
  };
}
