// The question before a flight of the airline: what was found, and what the pilot does with it. None of them books, changes or cancels.
import { foundCalls } from '../../answer.ts';
import type { ScenarioId } from '../../viewModel.ts';
import type { PressRow } from '../rows.ts';

export const found = {
  'found.fly': {
    on: 'Button "Fly this booking"; "Use this plan" with the plan that was shown', does: 'start the flight with the booking that is open, once it was seen to be the same', who: 'all', opens: 'yes', snapshot: true, works: 'act.book',
    send: ({ scenario, from, to, plan }: { scenario: ScenarioId; from: string; to: string; plan?: string }) => foundCalls.fly(scenario, { from, to }, plan),
  },
  'found.notItsPlan': { on: 'Link "Not this plan"', does: "not take that plan for the booking's", who: 'all', snapshot: true, send: ({ plan }: { plan: string }) => foundCalls.notItsPlan(plan) },
  'found.other': { on: 'Link "Another flight"', does: 'say what stays booked; start nothing beside it', who: 'all', snapshot: true, send: () => foundCalls.other() },
  'found.look': { on: 'Link or button "Look again"', does: 'look once more at what the pilot has', who: 'all', opens: 'yes', snapshot: true, send: () => foundCalls.look() },
  'found.back': { on: "wayPoint's page in front again after \"Open bookings\"", does: 'look once more, once for each opening', who: 'all', opens: 'yes', snapshot: true, send: () => foundCalls.back() },
  'found.goOn': { on: 'Link "Go on", where the bookings could not be read', does: 'start the flight; nothing is booked before a look shows that no booking is open', who: 'all', opens: 'yes', snapshot: true, works: 'act.book', send: () => foundCalls.goOn() },
  'found.signIn': { on: 'Button "Sign in"', does: "show the airline's window; the look goes on after it", who: 'all', opens: 'yes', snapshot: true, send: () => foundCalls.signIn() },
  'found.answer': { on: 'Button "Answer it"', does: 'open the page of the last flight, which asks about its report', who: 'all' },
  'found.leave': { on: 'Link "Fly without the airline"', does: 'end the look, for another way to fly', who: 'all', snapshot: true, send: () => foundCalls.leave() },
} as const satisfies Record<string, PressRow>;
