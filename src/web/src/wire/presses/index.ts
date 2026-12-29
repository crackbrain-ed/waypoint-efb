// The map of the presses. A press the page can do without the core has neither `send` nor `leads`: the page does it itself.
import type { PcPage } from '../../onThePc.ts';
import type { Session } from '../../session.ts';
import type { Snapshot } from '../../state.ts';
import type { PressRow } from '../rows.ts';
import { events } from './events.ts';
import { flight } from './flight.ts';
import { fly } from './fly.ts';
import { found } from './found.ts';
import { logbook } from './logbook.ts';
import { logbookAircraft } from './logbook.aircraft.ts';
import { logbookAirports } from './logbook.airports.ts';
import { logbookAnswerDescent } from './logbook.answer.descent.ts';
import { logbookAnswerEvening } from './logbook.answer.evening.ts';
import { logbookAnswerLanding } from './logbook.answer.landing.ts';
import { logbookAnswerPlan } from './logbook.answer.plan.ts';
import { logbookAnswers } from './logbook.answers.ts';
import { logbookApproach } from './logbook.approach.ts';
import { logbookEvenings } from './logbook.evenings.ts';
import { logbookFlight } from './logbook.flight.ts';
import { logbookFocus } from './logbook.focus.ts';
import { logbookGo } from './logbook.go.ts';
import { logbookHome } from './logbook.home.ts';
import { logbookLast20 } from './logbook.last20.ts';
import { logbookPassport } from './logbook.passport.ts';
import { logbookSet } from './logbook.set.ts';
import { logbookYou } from './logbook.you.ts';
import { pages } from './pages.ts';
import { plugins } from './plugins.ts';
import { settings } from './settings.ts';

export const presses = {
  ...fly, ...found, ...events, ...flight, ...pages, ...plugins, ...settings,
  ...logbook, ...logbookHome, ...logbookFlight, ...logbookSet, ...logbookAnswers, ...logbookAnswerLanding, ...logbookAnswerDescent, ...logbookAnswerPlan, ...logbookAnswerEvening, ...logbookLast20, ...logbookFocus, ...logbookGo, ...logbookPassport, ...logbookApproach, ...logbookYou, ...logbookAircraft, ...logbookAirports, ...logbookEvenings,
} as const;
export type Presses = typeof presses;
export type PressId = keyof Presses;

type Sends<Id extends PressId> = Presses[Id] extends { send: (args: infer A, session: Session) => Promise<infer R> } ? { args: A; answer: R } : never;
type Leads<Id extends PressId> = Presses[Id] extends { leads: (args: infer A) => PcPage } ? { args: A; answer: void } : never;
type Goes<Id extends PressId> = Sends<Id> | Leads<Id>;
/** The presses that leave the page: to the core, or to a site outside. */
export type SentId = { [Id in PressId]: [Goes<Id>] extends [never] ? never : Id }[PressId];
/** What a press takes; nothing where it takes nothing. */
export type ArgsOf<Id extends SentId> = unknown extends Goes<Id>['args'] ? [] : [Goes<Id>['args']] extends [void] ? [] : [args: Goes<Id>['args']];
export type AnswerOf<Id extends SentId> = Goes<Id>['answer'];

/** A press that answers with a snapshot is marked so, and no other is: else the page would hold an older state than it was given. */
type Mismarked = {
  [Id in PressId]: Presses[Id] extends { send: (...args: never[]) => Promise<infer R> }
    ? [R] extends [Snapshot] ? (Presses[Id] extends { snapshot: true } ? never : Id) : Presses[Id] extends { snapshot: true } ? Id : never
    : never;
}[PressId];
const marked: [Mismarked] extends [never] ? true : Mismarked = true;
void marked;

/** A row as the general rules read it: the arguments are not told here, press() has checked them. */
export const rowOf = (id: PressId) => presses[id] as unknown as PressRow<unknown>;
