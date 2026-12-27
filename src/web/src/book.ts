// What the new Logbook gets from the page around it: where the pilot is in it, the ways out of it, and the calls to the core.
import { createContext } from 'react';
import type { AnswerAsk, AnswerPageOf, AnswersView, ApproachesView, Coaching, Debrief, FlightMoments, FlightPage, FlightSetView, GoalChoice, Insights, MuteTopic, Seen } from './state.ts';
import type { HistoryCalls } from './useHistory.ts';

export type Tab = 'home' | 'you' | 'aircraft' | 'type' | 'airports' | 'airport' | 'evenings' | 'logbook';
/** The questions the flights answer. Each has a page of its own. */
export const questions = ['landing', 'runway', 'stable', 'descent', 'wind', 'night', 'plan', 'told', 'route', 'fuel', 'evening', 'atc'] as const;
export type Question = typeof questions[number];
/**
 * Where in Insights the pilot is; `key` names the type, the airport or the year. A page under a tab has one of the others: a question (Insights), a flight or a
 * set of flights (Flights), the goal (Insights) or the year (You). `set` is the set as the core reads it, not yet written for an address.
 * `type` is what the questions on Insights are of; `range` and `split` are choices on the page of one. '' is a choice the address has, but not whole.
 */
export interface Sub { tab: Tab; key?: string; q?: Question; flight?: string; set?: string; page?: 'goal' | 'year'; type?: string; range?: string; split?: string }
/** What a page is given back when the pilot comes back up to it: its choices, and where it was left. In memory, and of a page with a step down from it the simple ones in the browser's history too, for a reload. `away`: a debrief was opened from it, or it was left for Fly, and Back leads to it. `reading`: what the page reads itself is not there yet; `ready` is called when it is. */
export interface Kept { choices: Map<string, unknown>; left?: { scroll: number; press: string | null; nth: number }; away?: boolean; /** So many of its parts still read. */ reading?: number; ready?: () => void }
export interface InsightsCalls {
  insights: () => Promise<Insights>;
  approaches: (type?: string, count?: 10 | 20 | 21 | 50, range?: '50' | 'all') => Promise<ApproachesView>;
  /** The page of a flight, and its recording. */
  flightPage: (id: string) => Promise<FlightPage>;
  /** What was so at each minute of it. */
  moments: (id: string) => Promise<FlightMoments>;
  debrief: (id: string) => Promise<Debrief>;
  /** The page of a question, and that it was opened for a type. */
  answerPage: <Id extends Question>(id: Id, ask?: AnswerAsk) => Promise<AnswerPageOf<Id>>;
  /** The answers of another type than the one flown last. */
  answers: (type: string) => Promise<AnswersView>;
  /** The flights behind a number. */
  flightSet: (set: string) => Promise<FlightSetView>;
  seen: (id: Question, type?: string) => Promise<Seen>;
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
  /** The same kind of page in place of the open one: no step down, and the way back leads where it led. */
  beside: (sub: Sub) => void;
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
