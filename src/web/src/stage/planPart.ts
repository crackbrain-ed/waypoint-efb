// A list as it is drawn: what the plan says stands together under one heading that names the plan once, and what was read or measured stands
// before it, so that neither is taken for the other.
import type { Snapshot } from '../state.ts';
import { formatTime } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live } from '../wire/select.ts';
import type { StageRow } from './more.ts';

export type ListedRow = StageRow | { head: true; label: string; wire?: string; text?: string };

/** Whose plan it is and when it was read, for the heading. */
export const planSource = (s: Snapshot): string | null => { const taken = live.planTakenAt(s); return taken ? `${say('{planner}')}, read ${formatTime(taken)}` : null; };

/** `beside`: rows of the page itself. A plan value that stands alone keeps its tag where it is. From two in a row on they go under the heading, without a tag on each. */
export function inParts<T = never>(rows: readonly StageRow[], source: string | null, beside: readonly T[] = []): (ListedRow | T)[] {
  const facts = rows.filter((r) => !r.source || !source), ofPlan = (r?: StageRow) => r?.tag === 'plan';
  const together = facts.map((r, i) => ofPlan(r) && (ofPlan(facts[i - 1]) || ofPlan(facts[i + 1])));
  if (!together.includes(true)) return [...rows, ...beside];
  const about = facts.filter((r) => r.about);
  return [
    ...facts.filter((r, i) => !together[i] && !r.about), ...beside,
    { head: true, label: 'From the plan', ...(source && { wire: 'more.planRead', text: source }) }, ...facts.filter((_, i) => together[i]).map(({ tag: _, ...r }) => r),
    ...(about.length ? [{ head: true as const, label: 'About this time' }, ...about] : []),
  ];
}
