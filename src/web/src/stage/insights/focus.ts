// For the next flight: one thing, how often it was missed and on which flights, and the page that sets the goals. What a goal is, which bands
// there are, what was missed and what goes with it is the core's (Insights/FocusGoals.cs, Together.cs): here it becomes words and points.
import type { Question } from '../../book.ts';
import { dayText, plural } from '../../insights.ts';
import type { Band, Coaching, GoalChoice, GoalId, GoalView, Insights, LogRow, MeasureId, Pair, PlaceNote, SincePicked } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { isAnswered, questionOf } from './answers.ts';
import { goalNames, lower } from './conditions.ts';
import { gateOf, type GateSaid } from './last20.ts';
import { EVENING_AIM, lateBy, measures } from './measures.ts';
import { GOOD } from './touch.ts';
import { countedFor, wayTo, type Way } from './ways.ts';

export const words = {
  title: 'For the next flight', change: 'Change', make: 'Make it my goal', open: 'Open this flight', back: 'Insights',
  page: 'Your goal', close: 'Close', goals: 'Goal', second: 'Second goal', noSecond: 'No second goal', choose: 'Choose',
  secondExplain: 'A second thing to look for, beside the first.',
  band: 'Band', bandExplain: 'A landing rate in it counts. Softer is not better.', save: 'Save', pick: "Use wayPoint's pick", cancel: 'Cancel',
  reading: 'Reading the goals.', none: 'Nothing matches.', lost: "wayPoint isn't answering. Nothing was changed.",
  other: 'wayPoint is still at another change. Nothing was changed.',
};
/** In the place of a figure that rests on flights which have no values yet. */
export const COUNTED_ONCE = 'Counted once your flights are worked out';
/** The same where there is only room for a word: it was not looked at yet, which is not "Not recorded". */
export const NOT_WORKED_OUT = 'Not worked out yet';
/** The id of a choice that is none, for the first goal and for the second. */
export const NONE = 'none';
const toGo = (flights: number) => `${plural(flights, 'flight')} to go`;

/** The seven goals in the order of the page: the name, the aim, and the question whose page has more of it. The limits are the core's (InsightsRules.cs). */
const goals: Record<GoalId, { name: string; aim: string; q: Question }> = {
  descent: { name: goalNames.descent, aim: '2 min around it', q: 'descent' },
  stable: { name: goalNames.stable, aim: 'all parts inside the gate', q: 'stable' },
  touchdown: { name: goalNames.touchdown, aim: `${GOOD.to} G or less`, q: 'landing' },
  rate: { name: goalNames.rate, aim: 'in a band', q: 'landing' },
  threshold: { name: goalNames.threshold, aim: '2,500 ft or less', q: 'runway' },
  centreline: { name: goalNames.centreline, aim: '20 ft or less', q: 'runway' },
  pushback: { name: goalNames.pushback, aim: `${EVENING_AIM} min or less`, q: 'evening' },
};
const ORDER = Object.keys(goals) as GoalId[];
const bandText = ({ from, to }: Band) => `${from} to ${to} ft/min`;
const aimOf = ({ id, from, to }: GoalChoice) => (id === 'rate' && from !== null && to !== null ? bandText({ from, to }) : goals[id].aim);

// ---- The points of the last 20.

export interface FocusPoint { id: string; value: number | null; inBand: boolean; sign?: 'before'; name: string; figure: string; said: string }
/** The flights a goal is counted over: on the scale of its measure, or at the two gates. `alone`: only one has a value, so there is nothing to draw. */
export type FocusDrawing =
  | { kind: 'dots'; label: string; points: FocusPoint[]; chart: { form: 'dots'; band: Band; scale: Band; side: { at: number; text: string }[]; lines: true; head: [string, string]; signs: { in: string; out: string; before?: string; none: string; newest: string; band: string } } }
  | { kind: 'gates'; label: string; flights: { id: string; name: string; said: string }[]; rows: { id: string; name: string; short: string; values: GateSaid[] }[]; head: string; words: Record<GateSaid, string>; newest: string }
  | { kind: 'alone'; id: string; said: string };

interface Drawn { by: MeasureId | 'rate'; label: string; head: string; scale: Band; band: Band; side: { at: number; text: string }[]; key: string }
/** Where each measure is drawn. Both ends of the band stand on the scale. */
export const drawn: Record<Exclude<GoalId, 'stable' | 'rate'>, Drawn> = {
  descent: { by: 'descent', label: 'Start of descent against the plan', head: 'Start of descent', scale: { from: -6, to: 6 }, band: { from: -2, to: 2 }, side: [{ at: 0, text: 'plan' }, { at: 5, text: '+5' }, { at: -5, text: '\u22125' }], key: '2 min around the plan' },
  touchdown: { by: 'touchdown', label: 'G at touchdown', head: 'G at touchdown', scale: { from: 1, to: 1.7 }, band: { from: 1, to: GOOD.to }, side: [{ at: GOOD.to, text: `${GOOD.to} G` }, { at: GOOD.from, text: `${GOOD.from} G` }], key: `${GOOD.to} G or less` },
  threshold: { by: 'point', label: 'Feet past the threshold', head: 'Past the threshold', scale: { from: 0, to: 3000 }, band: { from: 0, to: 2500 }, side: [{ at: 2500, text: '2,500 ft' }, { at: 0, text: '0 ft' }], key: '2,500 ft or less' },
  centreline: { by: 'centreline', label: 'Feet off the centreline', head: 'Off the centreline', scale: { from: 0, to: 40 }, band: { from: 0, to: 20 }, side: [{ at: 20, text: '20 ft' }, { at: 0, text: '0 ft' }], key: '20 ft or less' },
  pushback: { by: 'pushback', label: 'Minutes from Dispatch to off blocks', head: 'Dispatch to off blocks', scale: { from: 0, to: 70 }, band: { from: 0, to: EVENING_AIM }, side: [{ at: EVENING_AIM, text: `${EVENING_AIM} min` }, { at: 0, text: '0 min' }], key: `${EVENING_AIM} min or less` },
};
function drawnBy({ id, from, to }: GoalView): Drawn {
  if (id !== 'rate') return drawn[id as keyof typeof drawn];
  const band = { from: from ?? 0, to: to ?? 0 };
  return { by: 'rate', label: 'Landing rate', head: 'Landing rate', scale: { from: 0, to: band.to + 100 }, band, side: [{ at: band.to, text: `${band.to} ft/min` }, { at: band.from, text: `${band.from} ft/min` }], key: bandText(band) };
}

const gateSaid = { yes: 'stable', not: 'not yet stable', none: 'not recorded' };
const stableSay = (stable: boolean | null) => (stable === null ? 'the gate at 1,000 ft not recorded' : `${stable ? '' : 'not '}stable at 1,000 ft`);

function pointOf(row: LogRow, met: boolean | null, goal: GoalId, by: Drawn['by'], view: Insights): FocusPoint {
  const name = dayText(row.date, view.today), value = met === null ? null : by === 'rate' ? row.rate : row.measures[view.measures.indexOf(by)] ?? null;
  if (value === null) return { id: row.id, value, inBand: false, name, figure: 'Not recorded', said: `${name}: not recorded, so it is not counted.` };
  if (goal === 'descent') {
    // It is judged by the second and shown in whole minutes: one just over the aim says so.
    const figure = met === false && Math.abs(value) <= 2 ? `just over ${lateBy(value, '')}` : lateBy(value, 'on the plan');
    return { id: row.id, value, inBand: row.stable1000 === true, ...(row.stable1000 === null && { sign: 'before' }), name, figure, said: `${name}: ${figure}, ${stableSay(row.stable1000)}.` };
  }
  const figure = by === 'rate' ? `${formatNumber(Math.round(value))} ft/min` : measures[by].figure(value, row.exact === true);
  return { id: row.id, value, inBand: met === true, name, figure, said: `${name}: ${figure}${goal === 'touchdown' && row.word ? `, a ${row.word} landing` : ''}, ${met ? 'met' : 'missed'}.` };
}

function drawingOf(goal: GoalView, view: Insights): FocusDrawing | null {
  const flown = goal.flights.flatMap(({ id, met }) => { const row = view.logbook.find((r) => r.id === id); return row ? [{ row, met }] : []; });
  if (!flown.some((f) => f.met !== null)) return null;
  const over = `your last ${plural(flown.length, 'flight')}`;
  if (goal.id === 'stable') {
    const said = ({ stable1000, stable500 }: LogRow) => `1,000 ft ${gateSaid[gateOf(stable1000)]}, 500 ft ${gateSaid[gateOf(stable500)]}`;
    const flights = flown.map(({ row }) => ({ id: row.id, name: dayText(row.date, view.today), said: said(row) }));
    if (flights.length === 1) return { kind: 'alone', id: flights[0].id, said: `${flights[0].name}: ${flights[0].said}.` };
    return {
      kind: 'gates', label: `Stable at 1,000 and 500 ft on ${over}`, head: 'Day', words: gateSaid, newest: 'the newest', flights,
      rows: ([['1000', '1,000 ft', '1,000', 'stable1000'], ['500', '500 ft', '500', 'stable500']] as const).map(([id, name, short, key]) => ({ id, name, short, values: flown.map(({ row }) => gateOf(row[key])) })),
    };
  }
  const { by, label, head, scale, band, side, key } = drawnBy(goal), points = flown.map(({ row, met }) => pointOf(row, met, goal.id, by, view)), told = points.filter((p) => p.value !== null);
  if (!told.length) return null;
  if (told.length === 1) return { kind: 'alone', id: told[0].id, said: told[0].said };
  // No G is too little: the aim reaches down as far as the scale does.
  const aim = goal.id === 'touchdown' ? { ...band, from: Math.min(band.from, ...told.map((p) => p.value!)) } : band;
  const signs = goal.id === 'descent' ? { in: 'stable at 1,000 ft', out: 'not stable', before: 'the gate not recorded' } : { in: 'met', out: 'missed' };
  return { kind: 'dots', label: `${label} on ${over}`, points, chart: { form: 'dots', band: aim, scale, side, lines: true, head: ['Day', head], signs: { ...signs, none: 'not counted', newest: 'the newest', band: key } } };
}

// ---- What is said of it.

export interface GoalSay {
  id: GoalId; name: string;
  /** One paragraph each. */
  lines: string[];
  /** The numbers of each line that open their flights. */
  ways: Way[][];
  /** What was left out of the count. */
  quiet: string | null;
  drawing: FocusDrawing | null;
  /** The question whose page has more of it. None while it has no answer, for then it has no page, and none where the goal before it has the same. */
  ask: { q: Question; text: string } | null;
  /** wayPoint only names it: what makes it the pilot's own goal. */
  make: GoalChoice | null;
}
export interface FocusSay {
  goals: GoalSay[];
  /** In the place of a goal. */
  said: string[];
  /** Goals can be set. */
  change: boolean;
}

/** The core's sentence at what goes with a goal and at what was missed since it was picked (Together.cs, FocusGoals.cs). */
const ALL_TYPES = 'Counted over all your types.';

/** Beside a goal of the touchdown, so that a soft landing far down the runway is not all that is seen. */
function placeSay({ values: { point, before, exact } }: PlaceNote): string {
  if (point === 0) return before ? 'Your last touchdown was just before the threshold.' : 'Your last touchdown was just past the threshold.';
  return `Your last touchdown was ${exact ? '' : 'about '}${formatNumber(Math.abs(point))} ft ${before ? 'before' : 'past'} the threshold.`;
}

/** "Missed on 12 of 20 flights on the XTWN, 8 of them late." The count says itself over which types it is. Which side a start of descent was missed on goes by the same flights. */
function missedSay({ id, type, flights, misses }: GoalView, view: Insights): string {
  const { missed, judged } = misses!, at = view.measures.indexOf('descent');
  const late = id === 'descent' ? flights.filter((f) => f.met === false && (view.logbook.find((r) => r.id === f.id)?.measures[at] ?? 0) > 0).length : null;
  const side = late === null || !missed ? '' : missed === 1 ? `, ${late ? 'late' : 'early'}` : late === 0 ? ', all of them early' : `, ${late === missed ? 'all' : late} of them late`;
  return `Missed on ${missed || 'none'} of ${plural(judged, 'flight')}${type ? ` on the ${type}` : view.types.length > 1 ? ' over all your types' : ''}${side}.`;
}

const forGoal = (id: GoalId, ways: Way[]) => countedFor(lower(goalNames[id]), ways);
const missedWays = ({ id, sets, misses }: GoalView): Way[] => (misses ? [...wayTo(sets, 'misses.missed', misses.missed, 'Missed on '), ...forGoal(id, wayTo(sets, 'misses.judged', misses.judged, `Missed on ${misses.missed || 'none'} of `))] : []);
/** The numbers of the core's sentence on what goes with a goal. */
function linkWays({ first, second, sets }: Pair): Way[] {
  const late = 'late: stable at 1,000 ft on ', others = 'All others: on ';
  return [...wayTo(sets, 'first.met', first.met, late), ...wayTo(sets, 'first.count', first.count, `${late}${first.met} of `), ...wayTo(sets, 'second.met', second.met, others), ...wayTo(sets, 'second.count', second.count, `${others}${second.met} of `)];
}
/** And of its two counts since a goal was picked. */
function sinceWays(id: GoalId, { since, before, sets }: SincePicked): Way[] {
  const now = 'Missed on ', then = 'Before: on ';
  return [...wayTo(sets, 'since.missed', since.missed, now), ...forGoal(id, wayTo(sets, 'since.judged', since.judged, `${now}${since.missed} of `)), ...wayTo(sets, 'before.missed', before.missed, then), ...forGoal(id, wayTo(sets, 'before.judged', before.judged, `${then}${before.missed} of `))];
}

/** The goal under which stands what goes with it: the first of the two the core's sentence speaks of. */
const linkedOf = ({ coaching, answers }: Insights) => (answers.goesWith ? coaching.goals.find((g) => (g.id === 'descent' || g.id === 'stable') && g.misses?.judged)?.id : undefined);

function goalSay(goal: GoalView, view: Insights): GoalSay {
  const { id, from, to, chosen, misses, since } = goal, { name, q } = goals[id], out = misses?.unjudged ?? 0;
  const linked = linkedOf(view) === id ? view.answers.goesWith!.words : null, aim = `The aim is ${aimOf(goal)}.`;
  const counted = !misses ? [`${COUNTED_ONCE}${view.waiting ? `: ${toGo(view.waiting)}` : ''}.`, aim]
    : !misses.judged ? [out ? `Not known yet. ${aim}` : `Not enough flights yet. ${aim}`] : [`${missedSay(goal, view)} ${linked ?? aim}`];
  const place = goal.try?.kind === 'place' ? [placeSay(goal.try)] : [];
  return {
    id, name, lines: [...counted, ...place, ...(since && misses ? [since.words] : [])],
    ways: [[...missedWays(goal), ...(linked ? linkWays(view.answers.goesWith!.pair) : [])], ...counted.slice(1).map(() => []), ...place.map(() => []), ...(since && misses ? [sinceWays(id, since)] : [])],
    quiet: out ? `${plural(out, 'flight')} can't be judged and ${out === 1 ? 'is' : 'are'} not counted.` : null,
    drawing: drawingOf(goal, view), ask: isAnswered(view, q) ? { q, text: questionOf(q) } : null, make: chosen ? null : { id, from, to },
  };
}

/** "7 so far.", or with several types how many on one and how many in all. */
function soFar({ types, flights, unreadable }: Insights): string {
  const all = flights + unreadable, one = Math.max(0, ...types.filter((t) => t.key).map((t) => t.flights));
  return one === all ? `${all} so far.` : `${one} on one type and ${all} in all so far.`;
}

/** One or two goals, or why there is none. */
export function focusSay(view: Insights): FocusSay {
  const { coaching } = view, none = (...said: string[]): FocusSay => ({ goals: [], said, change: coaching.open });
  if (!coaching.open) return none(`wayPoint names one thing after 10 flights on one type, or 20 in all. ${soFar(view)}`);
  if (!coaching.goals.length && coaching.waiting) return none(`wayPoint names one thing once your older flights are worked out: ${toGo(coaching.waiting)}. You can already choose one with Change.`);
  if (!coaching.goals.length) return none("wayPoint can't name one yet: in your last flights it found nothing missed 3 times. You can still choose one with Change.");
  // The core's sentence stands once, where it is said first.
  let told = false;
  const once = (line: string) => line.split(` ${ALL_TYPES}`).reduce((all, rest) => { const again = told; told = true; return `${all}${again ? '' : ` ${ALL_TYPES}`}${rest}`; });
  // Two goals of one question have the way to it once.
  const asked = new Set<Question>(), first = (ask: GoalSay['ask']) => (ask && !asked.has(ask.q) ? (asked.add(ask.q), ask) : null);
  return { goals: coaching.goals.map((g) => goalSay(g, view)).map((g) => ({ ...g, lines: g.lines.map(once), ask: first(g.ask) })), said: [], change: true };
}

// ---- The page that sets them.

/** What is chosen there. Without a first goal there is none, and wayPoint goes on naming one thing. */
export interface Draft { first: GoalId | null; second: GoalId | null; band: Band }

/** The pilot's own band stays: the one of the goal, else the one the landings are held against, where it is one of those on offer. */
export function draftOf({ goals: set, missed, bands }: Coaching): Draft {
  const own = [...set, ...missed].find((g) => g.id === 'rate'), band = bands.find((b) => b.from === own?.from && b.to === own.to) ?? bands[0];
  // What wayPoint only names is no goal of the pilot yet.
  const [first, second] = set.filter((g) => g.chosen);
  return { first: first?.id ?? null, second: second?.id ?? null, band };
}

const choiceOf = (id: GoalId) => ({ id, text: goals[id].name });
/** What stands in the box of the second goal. */
export const secondOf = ({ second }: Draft) => (second ? choiceOf(second) : { id: NONE, text: words.noSecond });
/** No goal twice. */
export const secondOptions = ({ choices }: Coaching, { first }: Draft) => [{ id: NONE, text: words.noSecond }, ...ORDER.filter((id) => choices.includes(id) && id !== first).map(choiceOf)];
export const withFirst = (draft: Draft, first: GoalId | null): Draft => ({ ...draft, first, second: first === null || draft.second === first ? null : draft.second });
export const hasBand = ({ first, second }: Draft) => first === 'rate' || second === 'rate';

export const bandChoice = (band: Band) => ({ id: `${band.from}-${band.to}`, text: bandText(band) });
export const bandOptions = ({ bands }: Coaching) => bands.map(bandChoice);
export const bandOf = ({ bands }: Coaching, id: string): Band | undefined => bands.find((b) => bandChoice(b).id === id);

export const goalsOf = ({ first, second, band }: Draft): GoalChoice[] =>
  [first, second].flatMap((id) => (id ? [{ id, from: id === 'rate' ? band.from : null, to: id === 'rate' ? band.to : null }] : []));

/** The page: over which flights is counted, and a row for each goal on offer and for none. */
export interface GoalPage { lead: string; rows: { id: GoalId | typeof NONE; name: string; aim: string; missed: string; quiet?: string }[] }
export function goalPage(view: Insights): GoalPage {
  const { choices, missed } = view.coaching, counts = missed.flatMap(({ misses }) => (misses ? [misses.judged + misses.unjudged] : [])), type = missed[0]?.type;
  const over = `on your last ${counts.length ? plural(counts[0], 'flight') : 'flights'}${type ? ` on the ${type}` : view.types.length > 1 ? ', over all your types' : ''}`;
  return {
    lead: `What wayPoint looks for in each of your flights. Missed is counted ${over}.`,
    rows: [
      ...ORDER.filter((id) => choices.includes(id)).map((id) => {
        const of = missed.find((m) => m.id === id), misses = of?.misses;
        return {
          id, name: goals[id].name, aim: aimOf(of ?? { id, from: null, to: null }),
          missed: !of ? 'not known' : !misses ? view.waiting ? toGo(view.waiting) : 'not known yet' : misses.judged ? `missed ${misses.missed} of ${misses.judged}` : 'not known yet',
          ...(misses?.judged && misses.unjudged ? { quiet: `${misses.unjudged} can't be judged` } : {}),
        };
      }),
      { id: NONE, name: 'No goal', aim: 'wayPoint goes on naming one thing', missed: '' },
    ],
  };
}

/** The name of a goal in a sentence. */
export const goalName = (goal: GoalChoice) => (goal.id === 'rate' ? `${goals.rate.name} ${aimOf(goal)}` : goals[goal.id].name);
/** After a refusal because the goals were changed elsewhere: what they are now. What was chosen stays beside it. */
export function nowSay({ goals: set }: Coaching): string {
  const names = set.map(goalName).join(' and ');
  return !names ? 'Now there is no goal.' : set[0].chosen ? `Now set: ${names}.` : `Now there is no goal of yours. wayPoint names: ${names}.`;
}
