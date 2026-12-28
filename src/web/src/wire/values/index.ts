// The map of the values: what stands on the pages, where each comes from, and what stands there when it can't be read.
import type { ValueRow } from '../rows.ts';
import { always } from './always.ts';
import { atc } from './atc.ts';
import { before } from './before.ts';
import { debrief } from './debrief.ts';
import { dispatch } from './dispatch.ts';
import { events } from './events.ts';
import { flying } from './flying.ts';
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
import { weather } from './weather.ts';

export const values = {
  ...always, ...before, ...events, ...dispatch, ...flying, ...atc, ...debrief, ...weather, ...pages, ...plugins, ...settings,
  ...logbook, ...logbookHome, ...logbookFlight, ...logbookSet, ...logbookAnswers, ...logbookAnswerLanding, ...logbookAnswerDescent, ...logbookAnswerPlan, ...logbookAnswerEvening, ...logbookLast20, ...logbookFocus, ...logbookGo, ...logbookPassport, ...logbookApproach, ...logbookYou, ...logbookAircraft, ...logbookAirports, ...logbookEvenings,
} as const;
export type ValueId = keyof typeof values;
export const valueRow = (id: ValueId): ValueRow => values[id];
