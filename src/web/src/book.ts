// What the new Logbook gets from the page around it: where the pilot is in it, the ways out of it, and the calls of today's Logbook. A tab
// without a new page is drawn by today's, with the view that is read already.
import { createContext, type ReactNode } from 'react';
import type { ApproachesView, Coaching, GoalChoice, Insights, MuteTopic } from './state.ts';
import type { HistoryCalls } from './useHistory.ts';

export type Tab = 'home' | 'approach' | 'you' | 'aircraft' | 'type' | 'airports' | 'airport' | 'evenings' | 'logbook';
/** Where in Insights the pilot is; `key` names the type or the airport. */
export interface Sub { tab: Tab; key?: string }
export interface InsightsCalls {
  insights: () => Promise<Insights>;
  approaches: () => Promise<ApproachesView>;
  saveGoals: (goals: GoalChoice[], version: string) => Promise<Coaching>;
  mute: (topic: MuteTopic, forGood: boolean) => Promise<Coaching>;
  unmute: (topic: MuteTopic) => Promise<Coaching>;
}

export interface Book extends InsightsCalls, Pick<HistoryCalls, 'history'> {
  sub: Sub;
  onSub: (sub: Sub) => void;
  /** Opens the debrief of a flight. */
  open: (flightId: string) => void;
  /** Goes to Fly. */
  start: () => void;
  /** Goes to the network's place in Settings. */
  network: () => void;
  /** Today's Logbook, at the same place. `calls` stand in for its own. */
  today: (calls: Partial<InsightsCalls>) => ReactNode;
}
export const BookContext = createContext<Book | null>(null);
