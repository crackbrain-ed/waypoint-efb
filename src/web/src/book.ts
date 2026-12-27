// What the new Logbook gets from the page around it: where the pilot is in it, the ways out of it, and the calls to the core.
import { createContext } from 'react';
import type { AnswerPageOf, ApproachesView, Coaching, FlightPage, GoalChoice, Insights, MuteTopic, Seen } from './state.ts';
import type { HistoryCalls } from './useHistory.ts';

export type Tab = 'home' | 'you' | 'aircraft' | 'type' | 'airports' | 'airport' | 'evenings' | 'logbook';
/** The questions the flights answer. Each has a page of its own. */
export const questions = ['landing', 'runway', 'stable', 'descent', 'wind', 'night', 'plan', 'told', 'route', 'fuel', 'evening', 'atc'] as const;
export type Question = typeof questions[number];
/**
 * Where in Insights the pilot is; `key` names the type, the airport or the year. A page under a tab has one of the others: a question (Insights), a flight or a
 * set of flights (Flights), the goal (Insights) or the year (You). `set` is the set as the core reads it, not yet written for an address.
 */
export interface Sub { tab: Tab; key?: string; q?: Question; flight?: string; set?: string; page?: 'goal' | 'year' }
/** What a page is given back when the pilot comes back up to it: its choices, and where it was left. In memory only. `reading`: what the page reads itself is not there yet; `ready` is called when it is. `away`: it was left for Fly, and Back leads to it. */
export interface Kept { choices: Map<string, unknown>; left?: { scroll: number; press: string | null; nth: number }; reading?: boolean; ready?: () => void; away?: true }
export interface InsightsCalls {
  insights: () => Promise<Insights>;
  approaches: () => Promise<ApproachesView>;
  /** The page of a flight: its two lines of the wind are in it. */
  flightPage: (id: string) => Promise<FlightPage>;
  /** The page of a question, and that it was opened. */
  answerPage: <Id extends Question>(id: Id) => Promise<AnswerPageOf<Id>>;
  seen: (id: Question) => Promise<Seen>;
  saveGoals: (goals: GoalChoice[], version: string) => Promise<Coaching>;
  mute: (topic: MuteTopic, forGood: boolean) => Promise<Coaching>;
  unmute: (topic: MuteTopic) => Promise<Coaching>;
}

export interface Book extends InsightsCalls, Pick<HistoryCalls, 'history'> {
  sub: Sub;
  /** Opens a tab, or a type or an airport of one. No step of the browser is made, and those that were made are taken off. */
  onSub: (sub: Sub) => void;
  /** One step down, to a page under a tab. */
  down: (sub: Sub) => void;
  /** The way back of such a page: the same step as the browser's Back. */
  up: () => void;
  /** Where the way back leads. */
  from: Sub;
  /** How many steps down the pilot is. */
  depth: number;
  kept: Kept;
  /** Opens the debrief of a flight. */
  open: (flightId: string) => void;
  /** Goes to Fly. */
  start: () => void;
  /** Goes to Fly with the two airports filled in, and nothing pressed there. Back leads here again. Null while Fly shows a flight. */
  plan: ((from: string, to: string) => void) | null;
  /** Goes to the network's place in Settings. */
  network: () => void;
}
export const BookContext = createContext<Book | null>(null);
