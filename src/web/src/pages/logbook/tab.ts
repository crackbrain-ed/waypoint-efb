// The parts of the Logbook. Each registers itself with a file of its own, pages/logbook/tabs/<name>.ts: { id, load }.
import type { Book, Question, Sub, Tab } from '../../book.ts';
import { yearsToldOf } from '../../stage/logbook.ts';
import type { Insights } from '../../state.ts';
import { gathered, type PageProps, type Part } from '../registry.ts';

/** What every part gets: the flights as they were read, and the ways out of it. */
export interface TabProps extends Pick<PageProps, 'lost' | 'place' | 'actions' | 'still'>, Pick<Book, 'onSub' | 'down' | 'beside' | 'up' | 'from' | 'open' | 'start' | 'network' | 'approaches' | 'flightPage' | 'debrief' | 'history'> {
  view: Insights;
  /** The type or the airport that is shown. */
  code?: string;
  /** The place itself: a page under a tab reads its question, its flight or its set here. */
  sub: Sub;
  /** Reads the flights again: after a change that every figure counts. */
  again: () => void;
  /** Takes a changed part of the view, as the answer to a goal that was saved gives it. */
  change: (part: Partial<Insights>) => void;
}
/** The pages under a tab: one frame for all questions, a flight, a set of flights, the goal and the year. */
type Down = 'answer' | 'flight' | 'set' | 'goal' | 'year';
export interface TabEntry extends Part<TabProps> {
  id: Tab | Down | 'approach';
  /** This part is the page of one question, and stands in place of the frame `answer`. */
  answers?: Question;
}

/** What the files register. */
export const parts: TabEntry[] = gathered(import.meta.glob<{ default: TabEntry }>('./tabs/*.ts', { eager: true }));
export const tabFor = (id: TabEntry['id']): TabEntry => parts.find((e) => e.id === id)!;

/** The page under a tab that a place names, null for a tab itself. */
const downOf = ({ q, flight, set, page }: Sub): Down | null => (q ? 'answer' : flight ? 'flight' : set ? 'set' : page ?? null);
export const isDown = (sub: Sub): boolean => downOf(sub) !== null;
/** The part a place is drawn by; nothing where no file registers it yet. */
export const partFor = (sub: Sub): TabEntry | undefined => (sub.q && parts.find((e) => e.answers === sub.q)) || parts.find((e) => e.id === (downOf(sub) ?? sub.tab));

/** A page under a tab that is there: a press that would open it stands only then. */
export const isMade = (sub: Sub): boolean => isDown(sub) && !!partFor(sub);

/** The tab that is marked: what is one press away marks where it is reached from. */
const under: Partial<Record<Tab, Tab>> = { type: 'aircraft', airport: 'airports' };
export const markedFor = (tab: Tab): Tab => under[tab] ?? tab;

/** A type or an airport that is no longer there is its list, and a page that is not made yet its tab. */
export function placeIn(view: Insights | null, sub: Sub): Sub {
  const { tab, key } = sub;
  if (view && sub.page === 'year' && !yearsToldOf(view).some((y) => !key || `${y.year.year}` === key)) return { tab };
  if (isDown(sub)) return partFor(sub) ? sub : { tab };
  if (view && tab === 'type' && !view.types.some((t) => t.key === key)) return { tab: 'aircraft' };
  if (view && tab === 'airport' && !view.airports.airports.some((a) => a.code === key)) return { tab: 'airports' };
  return { tab, key };
}
