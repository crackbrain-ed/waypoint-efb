// The Logbook, the pages of the questions: the plan, the briefing, the route and the fuel.
import { getFlightPage } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbookAnswerPlan = {
  'ins.plan.open': { on: '"Open the last flight" under the minutes against the plan', does: 'open its page', who: 'all' },
  'ins.told.open': { on: 'A flight with a storm or rough air', does: 'open its page', who: 'all' },
  'ins.told.all': { on: '"Show all" under them', does: 'show every one', who: 'all' },
  'ins.told.again': { on: '"Check again" at the wind of the last flight', does: 'read its page again', who: 'all', send: (id: string) => getFlightPage(id) },
  'ins.route.open': { on: 'A flight on the same route', does: 'open its page', who: 'all' },
  'ins.route.all': { on: '"Show all" under the flights on the same route', does: 'show every one', who: 'all' },
} as const satisfies Record<string, PressRow>;
