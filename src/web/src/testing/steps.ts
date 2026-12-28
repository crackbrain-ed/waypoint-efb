// The core's own table of the steps, as a test of the core keeps it, and a scene's step put into one of its states.
import { readFileSync } from 'node:fs';
import { rowOf } from '../stage/asks.ts';
import { stepOfAsk } from '../stage/stepNote.ts';
import type { PlanAsk, Snapshot, StepId, StepState } from '../state.ts';

/** `word`: the state's own name at the core. `limit`: in seconds; of what is tried again the wait before the second try. */
export interface TableRow { step: StepId; word: string; state: StepState['state']; on: StepState['on'] | null; why: StepState['why'] | null; outs: StepState['outs']; limit: number | null; tries: number | null; once: boolean }
export const stepTable: readonly TableRow[] = JSON.parse(readFileSync(new URL('../../../../tests/fixtures/steps/table.json', import.meta.url), 'utf8'));

const later = (at: string, seconds: number) => new Date(Date.parse(at) + seconds * 1000).toISOString();
/** A step in this row since then. */
export function stepIn({ step, state, on, why, outs, limit, tries, once }: TableRow, since: string, no = 2): StepState {
  const ends = limit !== null && ['working', 'waiting', 'tryingAgain'].includes(state) ? later(since, limit) : undefined, again = state === 'tryingAgain';
  return { step, state, since, outs, once, ...(on && { on }), ...(why && { why }), ...(ends && (again ? { nextTry: ends, try: no, ...(tries && { tries }) } : { until: ends })) };
}
export const rowIn = (step: StepId, word: string): TableRow => stepTable.find((r) => r.step === step && r.word === word) ?? (() => { throw new Error(`no ${step} ${word}`); })();

/** The step of an ask goes where its words are: a scene that says one thing and has another at the core was never there. */
export function toldFor(s: Snapshot, ask: PlanAsk, word?: string, since = ask.activity?.since ?? s.now): Snapshot {
  const now = stepOfAsk(s, ask.id, rowOf(s, ask).stop === 'book'), at = word ?? ask.activity?.at;
  if (!now || !at) return s;
  const step = stepIn(rowIn(now.step, at), since);
  s.steps = s.steps!.map((x) => (x === now ? step : x));
  return s;
}
