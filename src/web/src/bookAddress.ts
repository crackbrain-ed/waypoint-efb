// Where in the Logbook the pilot is, in this window's address: ?p=logbook&tab=Aircraft&key=XTWN, and the page of the events with the airport it
// says: ?p=events&key=XEXB. A reload stays there. It holds a tab and the code of a type or an airport, nothing else, and it is written over the
// address that is there: Back is not a way through the tabs.
import { useEffect, useRef } from 'react';
import type { Sub, Tab } from './components/InsightsShell.tsx';

const names: [Tab, string][] = [['home', 'Insights'], ['approach', 'Approach'], ['logbook', 'Flights'], ['you', 'You'], ['aircraft', 'Aircraft'], ['airports', 'Airports'], ['evenings', 'Evenings']];
/** A list, and the page of one of its codes. */
const ones: Partial<Record<Tab, Tab>> = { aircraft: 'type', airports: 'airport' };
const CODE = /^[A-Z0-9]{2,8}$/, AIRPORT = /^[A-Z0-9]{4}$/;

const said = (search: string, name: string): string | null => {
  // As it stands there: a tab and a code need no signs of an address.
  const all = search.replace(/^\?/, '').split('&').filter((part) => part.split('=')[0] === name);
  return all.length === 1 ? all[0].slice(name.length + 1) : null;
};

/** The page of the events, and the airport that is chosen on it. */
export interface EventsAddress { events: string | null }
/** Null: the address is not of the events. */
export function eventsFrom(search: string): EventsAddress | null {
  const key = said(search, 'key');
  return said(search, 'p') === 'events' ? { events: key && AIRPORT.test(key) ? key : null } : null;
}

/** Null: the address is not of the Logbook. A tab nobody knows is the Logbook's first, a key that is no code is left out. */
export function bookFrom(search: string): Sub | null {
  if (said(search, 'p') !== 'logbook') return null;
  const tab = names.find(([, name]) => name === said(search, 'tab'))?.[0] ?? 'logbook', one = ones[tab], key = said(search, 'key');
  return one && key && CODE.test(key) ? { tab: one, key } : { tab };
}

/** The address with this place in it, or with none. What else it holds stays as it is. */
export function bookInto(search: string, sub: Sub | EventsAddress | null): string {
  const parts = search.replace(/^\?/, '').split('&').filter((part) => part && !['p', 'tab', 'key'].includes(part.split('=')[0]));
  if (sub && 'events' in sub) parts.push('p=events', ...(sub.events && AIRPORT.test(sub.events) ? [`key=${sub.events}`] : []));
  else if (sub) {
    const list = (Object.keys(ones) as Tab[]).find((tab) => ones[tab] === sub.tab), name = names.find(([tab]) => tab === (list ?? sub.tab))![1];
    parts.push('p=logbook', `tab=${name}`, ...(list && sub.key && CODE.test(sub.key) ? [`key=${sub.key}`] : []));
  }
  return parts.length ? `?${parts.join('&')}` : '';
}

/** Keeps the address at `sub`; null is any other page. Not `on`: it is left alone. */
export function useBookAddress(on: boolean, sub: Sub | EventsAddress | null): void {
  const write = useRef(() => {});
  write.current = () => {
    if (!on) return;
    const { pathname, search, hash } = window.location, next = bookInto(search, sub);
    if (next !== search) window.history.replaceState(window.history.state, '', pathname + next + hash);
  };
  useEffect(() => write.current(), [on, sub]);
  // A step of the browser's history has the address it was left with.
  useEffect(() => {
    const again = () => write.current();
    window.addEventListener('popstate', again);
    return () => window.removeEventListener('popstate', again);
  }, []);
}
