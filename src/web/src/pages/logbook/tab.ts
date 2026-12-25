// The parts of the Logbook. Each registers itself with a file of its own, pages/logbook/tabs/<name>.ts: { id, load }. One that has none is
// drawn by today's page in the new frame.
import type { ReactNode } from 'react';
import type { Book, Sub, Tab } from '../../book.ts';
import type { Insights } from '../../state.ts';
import { gathered, type PageProps, type Part } from '../registry.ts';

/** What every part gets: the flights as they were read, and the ways out of it. */
export interface TabProps extends Pick<PageProps, 'lost' | 'place' | 'actions' | 'still'>, Pick<Book, 'onSub' | 'open' | 'start' | 'network' | 'approaches' | 'history'> {
  view: Insights;
  /** The type or the airport that is shown. */
  code?: string;
  /** Reads the flights again: after a change that every figure counts. */
  again: () => void;
  /** Takes a changed part of the view, as the answer to a goal that was saved gives it. */
  change: (part: Partial<Insights>) => void;
  /** What still stands of today's part, where the entry asks for it. It has the styles of today: it goes beside the new parts, never into one. */
  rest?: ReactNode;
}
export interface TabEntry extends Part<TabProps> {
  id: Tab;
  /** A part that is not whole yet: the sections of today's that are gone, by the names in before.css. Null: nothing of today's is left. */
  rest?: (view: Insights, isBuilt: (tab: Tab) => boolean) => readonly string[] | null;
}

const all: readonly TabEntry[] = gathered(import.meta.glob<{ default: TabEntry }>('./tabs/*.ts', { eager: true }));
export const tabFor = (tab: Tab): TabEntry | undefined => all.find(({ id }) => id === tab);

/** The tab that is marked: what is one press away marks where it is reached from. */
const under: Partial<Record<Tab, Tab>> = { approach: 'home', type: 'aircraft', airport: 'airports' };
export const markedFor = (tab: Tab): Tab => under[tab] ?? tab;

/** A type or an airport that is no longer there is its list. */
export function placeIn(view: Insights | null, { tab, key }: Sub): Sub {
  if (view && tab === 'type' && !view.types.some((t) => t.key === key)) return { tab: 'aircraft' };
  if (view && tab === 'airport' && !view.airports.airports.some((a) => a.code === key)) return { tab: 'airports' };
  return { tab, key };
}
