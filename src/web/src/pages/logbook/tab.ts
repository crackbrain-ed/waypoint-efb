// The parts of the Logbook. Each registers itself with a file of its own, pages/logbook/tabs/<name>.ts: { id, load }.
import type { Book, Sub, Tab } from '../../book.ts';
import { hasPage } from '../../stage/insights/answers.ts';
import { yearsToldOf } from '../../stage/logbook.ts';
import type { Insights } from '../../state.ts';
import { gathered, type PageProps, type Part } from '../registry.ts';

export type Changed = Partial<Insights> | ((now: Insights) => Partial<Insights>);
/** What every part gets: the flights as they were read, and the ways out of it. */
export interface TabProps extends Pick<PageProps, 'lost' | 'place' | 'actions' | 'still'>, Pick<Book, 'onSub' | 'down' | 'beside' | 'up' | 'from' | 'open' | 'start' | 'plan' | 'network' | 'approaches' | 'flightPage' | 'moments' | 'debrief' | 'answerPage' | 'answers' | 'flightSet' | 'seen' | 'history'> {
  view: Insights;
  /** The type or the airport that is shown. */
  code?: string;
  /** The place itself: a page under a tab reads its question, its flight or its set here. */
  sub: Sub;
  /** The number that led to a set, as it stood on the page before. */
  asked: { set: string; n: number } | null;
  /** Reads the flights again: after a change that every figure counts. */
  again: () => void;
  /** Takes a changed part of the view, as the answer to a goal that was saved gives it. A part that rests on the view is made from the newest. */
  change: (part: Changed) => void;
}
/** The pages under a tab: one frame for all questions, a flight, a set of flights, the goal and the year. */
type Down = 'answer' | 'flight' | 'set' | 'goal' | 'year';
export interface TabEntry extends Part<TabProps> {
  id: Tab | Down;
}

/** What the files register. */
export const parts: TabEntry[] = gathered(import.meta.glob<{ default: TabEntry }>('./tabs/*.ts', { eager: true }));
export const tabFor = (id: TabEntry['id']): TabEntry => parts.find((e) => e.id === id)!;

/** The page under a tab that a place names, null for a tab itself. */
const downOf = ({ q, flight, set, page }: Sub): Down | null => (q ? 'answer' : flight ? 'flight' : set ? 'set' : page ?? null);
export const isDown = (sub: Sub): boolean => downOf(sub) !== null;
/** The part a place is drawn by; nothing where no file registers it yet. */
export const partFor = (sub: Sub): TabEntry | undefined => parts.find((e) => e.id === (downOf(sub) ?? sub.tab));

/** A page under a tab that is there: a press that would open it stands only then. */
export const isMade = (sub: Sub): boolean => isDown(sub) && !!partFor(sub);

/** The tab that is marked: what is one press away marks where it is reached from. */
const under: Partial<Record<Tab, Tab>> = { type: 'aircraft', airport: 'airports' };
export const markedFor = (tab: Tab): Tab => under[tab] ?? tab;

/** A type or an airport that is no longer there is its list. A page that is not made yet is its tab, and so is a question that has none. */
export function placeIn(view: Insights | null, sub: Sub): Sub {
  const { tab, key } = sub;
  if (view && sub.page === 'year' && !yearsToldOf(view).some((y) => !key || `${y.year.year}` === key)) return { tab };
  if (isDown(sub)) {
    const part = partFor(sub);
    // Whether an answer of another type or range is there is not in the view: its page says so.
    const chosen = sub.type !== undefined || sub.range !== undefined || sub.split !== undefined;
    return part && !(view && part.id === 'answer' && !chosen && !hasPage(view, sub.q!)) ? sub : { tab };
  }
  if (view && tab === 'type' && !view.types.some((t) => t.key === key)) return { tab: 'aircraft' };
  if (view && tab === 'airport' && !view.airports.airports.some((a) => a.code === key)) return { tab: 'airports' };
  return { tab, key, ...(tab === 'home' && sub.type !== undefined && { type: sub.type }) };
}
