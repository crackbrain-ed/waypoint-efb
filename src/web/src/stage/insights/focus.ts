// Your focus: the goals with what the core counted for each, and the form that changes them. What a goal is and which bands there are is the
// core's; the sheet only says early what the core would refuse.
import { goalName, plural } from '../../insights.ts';
import { noteText } from '../../score.ts';
import type { Band, Coaching, GoalChoice, GoalId } from '../../state.ts';

export interface GoalSay { id: string; name: string; count?: string; notes: string[] }

export const words = {
  title: 'Your focus', change: 'Change', close: 'Close', first: 'Goal', second: 'Second goal', noSecond: 'No second goal', choose: 'Choose',
  firstExplain: 'What wayPoint looks for in each of your flights.', secondExplain: 'A second thing to look for, beside the first.',
  from: 'Band from, ft/min', to: 'Band to, ft/min', save: 'Save', pick: "Use wayPoint's pick", cancel: 'Cancel',
  reading: 'Reading the goals.', none: 'Nothing matches.', lost: "wayPoint isn't answering. Nothing was changed.",
  other: 'wayPoint is still at another change. Nothing was changed.',
};
/** The second goal's id when there is none. */
export const NO_SECOND = 'none';

/** One or two goals, or why there is none. */
export function goalsSay(coaching: Coaching): GoalSay[] {
  if (!coaching.open) return [{ id: 'closed', name: 'No goal yet', count: 'Goals after 20 flights', notes: ['wayPoint needs to know your own range before it suggests one. Nothing to set up.'] }];
  if (!coaching.goals.length) return [{ id: 'unpicked', name: "wayPoint can't pick a goal yet", notes: ['Too few of your flights can be judged for any of them. You can still choose one with Change.'] }];
  return coaching.goals.map((goal) => {
    const { last, met, unjudged } = goal;
    return {
      id: goal.id, name: goalName(goal),
      count: !last.length ? unjudged ? 'Not known yet' : 'Not enough flights yet' : met ? `${met} of your last ${last.length}` : `Not yet in your last ${last.length}`,
      notes: [...(unjudged > 0 ? [`${plural(unjudged, 'flight')} can't be judged and ${unjudged === 1 ? 'is' : 'are'} not counted.`] : []), ...(goal.try ? [noteText(goal.try).line] : [])],
    };
  });
}

/** What stands in the sheet. The band is as it was typed. */
export interface Draft { first: GoalId; second: GoalId | null; from: string; to: string }

export function draftOf({ goals, choices, bands }: Coaching): Draft {
  const rate = goals.find((g) => g.id === 'rate');
  return { first: goals[0]?.id ?? choices[0], second: goals[1]?.id ?? null, from: `${rate?.from ?? bands[0].from}`, to: `${rate?.to ?? bands[0].to}` };
}

const nameOf = (id: GoalId) => (id === 'rate' ? 'Landing rate in a band' : goalName({ id, from: null, to: null }));
export const choiceOf = (id: GoalId) => ({ id, text: nameOf(id) });
export const firstOptions = ({ choices }: Coaching) => choices.map(choiceOf);
/** No goal twice. */
export const secondOptions = ({ choices }: Coaching, { first }: Draft) => [{ id: NO_SECOND, text: words.noSecond }, ...choices.filter((id) => id !== first).map(choiceOf)];
export const withFirst = (draft: Draft, first: GoalId): Draft => ({ ...draft, first, second: draft.second === first ? null : draft.second });
export const hasBand = ({ first, second }: Draft) => first === 'rate' || second === 'rate';

const listed = (bands: readonly Band[]) => bands.map((b) => `${b.from} to ${b.to}`).join(', ');
export const bandsSay = ({ bands }: Coaching) => `One of these: ${listed(bands)}.`;

/** Why this band can't be saved, and at which of its two fields. */
export function bandFault(draft: Draft, { bands }: Coaching): { at: 'from' | 'to'; text: string } | null {
  if (!hasBand(draft)) return null;
  for (const at of ['from', 'to'] as const) {
    const typed = draft[at].trim();
    if (/^[-\u2212]/.test(typed)) return { at, text: 'A landing rate is never under 0 here.' };
    if (!/^\d+$/.test(typed)) return { at, text: 'Type a whole number.' };
  }
  const from = Number(draft.from), to = Number(draft.to);
  if (from >= to) return { at: 'to', text: 'The second number must be the higher one.' };
  return bands.some((b) => b.from === from && b.to === to) ? null : { at: 'to', text: `wayPoint has no such band. ${bandsSay({ bands } as Coaching)}` };
}

export const goalsOf = ({ first, second, from, to }: Draft): GoalChoice[] =>
  [first, second].flatMap((id) => (id ? [{ id, from: id === 'rate' ? Number(from) : null, to: id === 'rate' ? Number(to) : null }] : []));

/** After a refusal because the goals were changed elsewhere: what they are now. What was typed stays beside it. */
export function nowSay({ goals }: Coaching): string {
  const names = goals.map(goalName).join(' and ');
  return !names ? 'Now there is no goal.' : goals[0].chosen ? `Now set: ${names}.` : `Now set by wayPoint: ${names}.`;
}
