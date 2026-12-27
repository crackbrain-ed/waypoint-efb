// Your focus: the goals with what the core counted for each, and the form that changes them. What a goal is and which bands there are is the
// core's: the sheet offers those and no other.
import { goalName, plural } from '../../insights.ts';
import { formatNumber } from '../../wire/format.ts';
import { noteText } from '../../score.ts';
import type { Band, Coaching, GoalChoice, GoalId, PlaceNote } from '../../state.ts';

export interface GoalSay { id: string; name: string; count?: string; notes: string[] }

export const words = {
  title: 'Your focus', change: 'Change', close: 'Close', first: 'Goal', second: 'Second goal', noSecond: 'No second goal', choose: 'Choose',
  firstExplain: 'What wayPoint looks for in each of your flights.', secondExplain: 'A second thing to look for, beside the first.',
  band: 'Band', bandExplain: 'A landing rate in it counts. Softer is not better.', save: 'Save', pick: "Use wayPoint's pick", cancel: 'Cancel',
  reading: 'Reading the goals.', none: 'Nothing matches.', lost: "wayPoint isn't answering. Nothing was changed.",
  other: 'wayPoint is still at another change. Nothing was changed.',
};
/** In the place of a figure that rests on flights which have no values yet. */
export const COUNTED_ONCE = 'Counted once your flights are worked out';
/** The same where there is only room for a word: it was not looked at yet, which is not "Not recorded". */
export const NOT_WORKED_OUT = 'Not worked out yet';
/** The second goal's id when there is none. */
export const NO_SECOND = 'none';

/** Beside a goal of the touchdown, so that a soft landing far down the runway is not all that is seen. */
function placeSay({ values: { point, before } }: PlaceNote): string {
  if (point === 0) return before ? 'Your last touchdown was just before the threshold.' : 'Your last touchdown was just past the threshold.';
  return `Your last touchdown was about ${formatNumber(Math.abs(point))} ft ${before ? 'before' : 'past'} the threshold.`;
}

/** One or two goals, or why there is none. */
export function goalsSay(coaching: Coaching): GoalSay[] {
  if (!coaching.open) return [{ id: 'closed', name: 'No goal yet', count: 'Goals after 10 flights on one type, or 20 in all', notes: ['wayPoint needs to know your own range before it suggests one. Nothing to set up.'] }];
  if (!coaching.goals.length && coaching.waiting) return [{ id: 'waits', name: 'No goal picked yet', notes: ['wayPoint picks one once your older flights are worked out. You can already choose one with Change.'] }];
  if (!coaching.goals.length) return [{ id: 'unpicked', name: "wayPoint can't pick a goal yet", notes: ['In the flights wayPoint looked at, it found no goal missed 3 times. You can still choose one with Change.'] }];
  return coaching.goals.map((goal) => {
    const { last, met, unjudged, type, waits } = goal, on = type ? ` on the ${type}` : '';
    return {
      id: goal.id, name: goalName(goal),
      count: waits ? COUNTED_ONCE : !last.length ? unjudged ? 'Not known yet' : 'Not enough flights yet' : met ? `${met} of your last ${last.length}${on}` : `Not yet in your last ${last.length}${on}`,
      notes: [...(unjudged > 0 ? [`${plural(unjudged, 'flight')} can't be judged and ${unjudged === 1 ? 'is' : 'are'} not counted.`] : []), ...(goal.try ? [goal.try.kind === 'place' ? placeSay(goal.try) : noteText(goal.try).line] : [])],
    };
  });
}

/** What stands in the sheet. */
export interface Draft { first: GoalId; second: GoalId | null; band: Band }

export function draftOf({ goals, choices, bands }: Coaching): Draft {
  const rate = goals.find((g) => g.id === 'rate');
  return { first: goals[0]?.id ?? choices[0], second: goals[1]?.id ?? null, band: rate && rate.from !== null && rate.to !== null ? { from: rate.from, to: rate.to } : bands[0] };
}

const nameOf = (id: GoalId) => (id === 'rate' ? 'Landing rate in a band' : goalName({ id, from: null, to: null }));
export const choiceOf = (id: GoalId) => ({ id, text: nameOf(id) });
export const firstOptions = ({ choices }: Coaching) => choices.map(choiceOf);
/** No goal twice. */
export const secondOptions = ({ choices }: Coaching, { first }: Draft) => [{ id: NO_SECOND, text: words.noSecond }, ...choices.filter((id) => id !== first).map(choiceOf)];
export const withFirst = (draft: Draft, first: GoalId): Draft => ({ ...draft, first, second: draft.second === first ? null : draft.second });
export const hasBand = ({ first, second }: Draft) => first === 'rate' || second === 'rate';

export const bandChoice = ({ from, to }: Band) => ({ id: `${from}-${to}`, text: `${from} to ${to} ft/min` });
export const bandOptions = ({ bands }: Coaching) => bands.map(bandChoice);
export const bandOf = ({ bands }: Coaching, id: string): Band | undefined => bands.find((b) => bandChoice(b).id === id);

export const goalsOf = ({ first, second, band }: Draft): GoalChoice[] =>
  [first, second].flatMap((id) => (id ? [{ id, from: id === 'rate' ? band.from : null, to: id === 'rate' ? band.to : null }] : []));

/** After a refusal because the goals were changed elsewhere: what they are now. What was chosen stays beside it. */
export function nowSay({ goals }: Coaching): string {
  const names = goals.map(goalName).join(' and ');
  return !names ? 'Now there is no goal.' : goals[0].chosen ? `Now set: ${names}.` : `Now set by wayPoint: ${names}.`;
}
