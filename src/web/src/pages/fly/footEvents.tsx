// The line above an airport's name in the foot: an event that counts there for this flight. A press opens the page of the events.
import { useContext, useMemo, type ReactNode } from 'react';
import type { ScreenStage } from '../../flightScreen.ts';
import type { EventsView } from '../../events.ts';
import { flightNow, footEvents, type EventsFlight, type FootEvent } from '../../stage/events.ts';
import { StartContext } from '../../startView.ts';
import { useTools } from '../../tools.ts';
import { EventLine } from '../../ui/data/EventLine.tsx';
import { useEvents } from '../../useEvents.ts';
import { live } from '../../wire/select.ts';
import type { Told } from '../registry.ts';

type Lines = Partial<Record<'from' | 'to', ReactNode>>;
const line = (event: FootEvent | null, onOpen: () => void) => event && <EventLine event={event} opens="opens Events" wire="evt.foot" press="evt.open" onOpen={onOpen} />;
export function eventLines(view: EventsView | null, flight: EventsFlight | null, airline: string | null, onOpen: () => void): Lines {
  const { from, to } = footEvents(view, flight, airline);
  return { from: line(from, onOpen), to: line(to, onOpen) };
}

/** During the flight, until it has landed. It asks only for what the core holds. */
export function useFootEvents(told: Told, stage: ScreenStage): Lines | undefined {
  const start = useContext(StartContext), flight = flightNow(told, stage), names = useTools(), { view } = useEvents(start?.reads.events, !!flight && !flight.landed), airline = live.listsAirline(told)?.name ?? null;
  // What is drawn stays the same until an event comes or goes.
  const key = JSON.stringify(footEvents(view, flight, airline)), open = start?.events?.open;
  return useMemo(() => (open && view && flight ? eventLines(view, flight, airline, () => open(null)) : undefined), [key, names, !!open]);
}
