// Where the descent began, against the plan's point: the last flights as points around the plan, the time flown level on the way down, and what
// goes with a late one. What was not recorded says so and is never a zero.
import type { DescentOn, DescentPage, Insights } from '../../state.ts';
import { flightName } from './approach.ts';
import { answerIn } from './answers.ts';
import { lateBy } from './measures.ts';

/** As late or as early as this counts as on the plan (Insights/InsightsRules.cs, DescentMinutes). */
const NEAR = 2;
export const words = { open: 'Open this flight', level: 'Level on the way down', longest: 'Longest level', levelNote: 'Counted from the start of the descent to 3,000 ft above the touchdown. With a low cruise a level on the way down can count as cruise.' };
export const chart = {
  form: 'dots' as const, band: { from: -NEAR, to: NEAR }, scale: { from: -6, to: 6 }, lines: true, side: [{ at: 0, text: 'plan' }, { at: 5, text: '+5 min' }, { at: -5, text: '-5 min' }],
  head: ['Flight', 'Start of descent'] as [string, string], signs: { in: 'stable at 1,000 ft', out: 'not stable', none: 'not recorded', newest: 'the last flight', band: '2 min around the plan' },
};
/** `all`: how many all of them are. A phone draws the newest of them. */
export const labelOf = (shown: number, all: number | null = null) => `Start of descent against the plan over ${shown === all ? 'all' : 'your last'} ${shown} flights with this type`;

/** Judged on the minutes as they are and said in whole ones: one just over the 2 says so. */
function against(minutes: number): string {
  const shown = Math.round(minutes);
  return `${Math.abs(minutes) > NEAR && Math.abs(shown) <= NEAR ? 'just over ' : ''}${lateBy(shown, 'on the plan')}`;
}
const whole = (level: number) => (level ? `${level} min flown level on the way down` : 'nothing flown level on the way down');
function pointOf(flight: DescentOn, today: string) {
  const { id, minutes, level, stable1000: stable } = flight, name = flightName(flight, today), figure = minutes === null ? 'Not recorded' : against(minutes);
  const approach = stable === null ? 'the gate at 1,000 ft not recorded' : `${stable ? '' : 'not '}stable at 1,000 ft`;
  return {
    id, value: minutes, inBand: stable === true, ...(stable === null && minutes !== null && { sign: 'none' as const }), name, figure,
    said: `${name}: ${minutes === null ? 'start of descent not recorded' : figure}, ${approach}, ${level === null ? 'level time not recorded' : whole(level)}.`,
  };
}

/** The points with the oldest first, and the level time under them. */
export function descentOf({ flights }: Pick<DescentPage, 'flights'>, view: Insights, all = false) {
  const answer = answerIn(view, 'descent'), middle = answer?.id === 'descent' && !answer.alone ? answer.values?.level ?? null : null, levels = flights.flatMap((f) => (f.level === null ? [] : [f.level]));
  return {
    title: flights.length === 1 ? 'The last flight' : `${all ? 'All' : 'Last'} ${flights.length} flights`, points: flights.map((f) => pointOf(f, view.today)),
    level: [
      ...(middle && middle.value !== null ? [{ id: 'middle', label: words.level, figure: `${middle.value}`, unit: `min, middle of ${middle.count}` }] : []),
      ...(levels.length ? [{ id: 'longest', label: levels.length > 1 ? words.longest : words.level, figure: `${Math.max(...levels)}`, unit: 'min' }] : []),
    ],
  };
}
