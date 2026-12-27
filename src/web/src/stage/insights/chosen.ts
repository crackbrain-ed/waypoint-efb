// One of the seven values, pressed: its large figure, the twenty flights before with the usual, and the way to its question.
import { dayText, plural } from '../../insights.ts';
import { REASON_WORDS } from '../../score.ts';
import type { Insights, LogRow, Measure, MeasureId, QuestionId } from '../../state.ts';
import { flownRoute } from '../logbook.ts';
import { hasPage, questionOf } from './answers.ts';
import { measures, rowSaid } from './measures.ts';

export const chosenWords = { back: 'Back to what was different', first: 'Back to the first figure', open: 'Open this flight', signs: { in: 'a flight', newest: 'this flight', none: 'not known', goal: 'your usual' }, form: 'dots' as const };
const QUESTIONS: Record<MeasureId, QuestionId> = { descent: 'descent', speed: 'stable', touchdown: 'landing', point: 'runway', centreline: 'runway', airTime: 'plan', pushback: 'evening' };
const LAST = 20;

/** The dots of the last 20 and this one, from the oldest on. A value of one type alone counts the flights on it. */
function lastOf(m: Measure, row: LogRow, view: Insights) {
  const at = view.logbook.findIndex((r) => r.id === row.id), place = view.measures.indexOf(m.id), { oneType, figure, name } = measures[m.id];
  const valueOf = (r: LogRow) => (r.id === row.id ? m.value : r.measures[place] ?? null);
  const before = at < 0 || (oneType && row.aircraft === null) ? [] : view.logbook.slice(at + 1).filter((r) => valueOf(r) !== null && (!oneType || r.aircraft === row.aircraft)).slice(0, LAST).reverse();
  if (!before.length) return null;
  const points = [...before, row].map((r) => {
    const value = valueOf(r), day = dayText(r.date, view.today), text = value === null ? 'not known' : figure(value, r.exact === true);
    return { id: r.id, value, inBand: true, name: day, figure: text, said: `${day}, ${flownRoute(r)}: ${text}.`, strong: text };
  });
  const values = points.flatMap((p) => (p.value === null ? [] : [p.value])), low = Math.min(...values), high = Math.max(...values), air = (high - low) * 0.06 || 1, usual = m.usual && { from: m.usual.from, to: m.usual.to };
  return {
    title: `${name}, ${before.length === 1 ? 'the flight before' : `the last ${before.length}`} and this one`, head: ['Flight', name] as [string, string], points, scale: { from: low - air, to: high + air },
    side: [...new Set(usual ? [usual.to, usual.from] : [high, low])].map((v) => ({ at: v, text: figure(v, true) })), ...(usual && { goal: usual }),
  };
}
export type Chosen = ReturnType<typeof chosenOf>;
export function chosenOf(m: Measure, row: LogRow, view: Insights, types: number) {
  const { name, lead } = measures[m.id], q = QUESTIONS[m.id], known = m.value !== null;
  return {
    id: m.id, name,
    lead: known ? { ...lead(m.value!, { exact: row.exact === true, word: row.word }), landing: false } : { figure: null, sign: `${name} not known`, landing: false },
    say: [known ? null : m.reason && REASON_WORDS[m.reason], rowSaid(m, types)].filter(Boolean).join(' ') || null,
    last: lastOf(m, row, view), ask: hasPage(view, q) ? { q, text: questionOf(q) } : null,
  };
}
/** For who can't see the dots. */
export const dotsSay = (title: string) => (shown: number) => `${title}: ${plural(shown, 'flight')}.`;
