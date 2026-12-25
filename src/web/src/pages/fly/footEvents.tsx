// The line above an airport's name in the foot: an event that counts there for this flight. A press opens the page of the events.
import { useContext, useMemo, type ReactNode } from 'react';
import type { ScreenStage } from '../../flightScreen.ts';
import type { EventsFlight, EventsView } from '../../events.ts';
import { airlineName, flightNow, footEvents, type FootEvent } from '../../stage/events.ts';
import { StartContext } from '../../startView.ts';
import { useTools } from '../../tools.ts';
import { EventLine } from '../../ui/data/EventLine.tsx';
import { useEvents } from '../../useEvents.ts';
import type { Told } from '../registry.ts';

type Lines = Partial<Record<'from' | 'to', ReactNode>>;
/** `onOpen` is told the airport of the line. `disabled`: it stands there and can't be pressed now. */
export function eventLines(view: EventsView | null, flight: EventsFlight | null, airline: string | null, onOpen: (airport: string | null) => void, disabled = false): Lines {
  const events = footEvents(view, flight, airline);
  const line = (end: 'from' | 'to') => { const event: FootEvent | null = events[end]; return event && <EventLine event={event} opens="opens Events" wire="evt.foot" press="evt.open" disabled={disabled} onOpen={() => onOpen(flight?.[end] ?? null)} />; };
  return { from: line('from'), to: line('to') };
}

/** During the flight, until it has landed. It asks only for what the core holds. */
export function useFootEvents(told: Told, stage: ScreenStage): Lines | undefined {
  const start = useContext(StartContext), flight = flightNow(told, stage), names = useTools(), { view } = useEvents(start?.reads.events, !!flight && !flight.landed), airline = airlineName(told);
  // What is drawn stays the same until an event comes or goes.
  const key = JSON.stringify([footEvents(view, flight, airline), flight?.from, flight?.to]), open = start?.events?.open;
  return useMemo(() => (open && view && flight ? eventLines(view, flight, airline, (airport) => open(null, airport)) : undefined), [key, names, !!open]);
}
