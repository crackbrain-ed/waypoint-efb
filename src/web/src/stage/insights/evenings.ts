// The evenings: how long it takes from Dispatch to off blocks, where the time of the last one went, and what the checks caught. The times and
// the median are the core's, the words are today's (insights.ts). None of it is a score, and nothing here praises or warns.
import { blockText, caughtText, dayName, dayText, PIECE_WORDS, plural, routeText, untold } from '../../insights.ts';
import type { Account, AccountPart, EveningOn, Insights, Piece, StepMiddle } from '../../state.ts';
import { CANT_TELL, formatNumber, formatTime } from '../../wire/format.ts';
import { answerIn, answerSay, isAnswered } from './answers.ts';
import { CHANGED_FROM } from './answers/words.ts';
import { changedOf } from './changed.ts';
import { measuredBy } from './measured.ts';
import { EVENING_AIM } from './measures.ts';
import { STEPS as STEP_NAMES } from './slip.ts';

export const words = { last: 'Last evening', caught: 'What the checks caught', none: 'No flight from Dispatch to off blocks yet.', open: 'Open this flight', notKept: 'Not kept before 1.0.16.', notRead: 'No service was read on this evening.', noEnd: "A service was read, but wayPoint doesn't know its end.", notWhole: 'A service was read, not from its start to its end.', fact: 'A fact about your evenings, not part of any score.' };
export const lineWords = { head: ['Part', 'Time'] as [string, string], signs: { ...PIECE_WORDS, mark: 'A newer plan read' } };
export const stepWords = { label: 'The steps from Dispatch to off blocks', sign: 'the middle' };
export const dotWords = { form: 'dots' as const, lines: true, head: ['Evening', 'Dispatch to off blocks'] as [string, string], usual: 'The middle of the last 5', none: 'Not yet: it needs five evenings', signs: { in: 'an evening', newest: 'the last one', usual: 'the middle of the last 5' } };
/** From so many evenings on a step has its middle (Insights/InsightsRules.cs). */
const MIDDLE_FROM = 8;

const STEPS = { book: 'Book', plan: 'Plan', file: 'File' };
/** wayPoint's own step by its name, where the recording holds it. Without one the words of the kind stand. */
export const pieceWord = ({ kind, step }: Pick<Piece, 'kind' | 'step'>) => (kind === 'waypoint' && step !== null && STEPS[step]) || PIECE_WORDS[kind];
/** A piece that was there never lasts "0 min". */
const lasted = (minutes: number) => (Math.round(minutes) < 1 ? 'under 1 min' : blockText(minutes));

const SHARES = { tool: 'waiting for a tool', services: 'of services at the stand', pilot: 'of your own time', waypoint: "of wayPoint's own steps", unknown: 'not told apart' };
/** The core's whole minutes, which add up to the evening. */
const sharesOf = ({ steps }: Account): string => Object.entries(SHARES).flatMap(([id, text]) => { const shown = steps.find((s) => s.id === id)?.shown; return shown ? [`${formatNumber(shown)} min ${text}`] : []; }).join(', ');

/** Why the services have no minutes. */
const whyNone = (reason: AccountPart['reason']) => (reason === 'notKept' ? words.notKept : reason === 'noEnd' ? words.noEnd : reason === 'noTimes' ? words.notWhole : words.notRead);
const SERVICES: Record<string, string> = { boarding: 'boarding', fuel: 'fuel', catering: 'catering' };
/** Each service has its own length: they are never added up. */
function servicesSay({ services, servicesOverlap }: Account): string {
  let unit = ' min';
  const each = services.map(({ service, minutes, runs, whole }) => {
    if (minutes === null) return `${SERVICES[service]} ${CANT_TELL}${whole && runs ? ` (${whole} of ${runs} runs read to the end)` : ''}`;
    const text = `${SERVICES[service]} ${formatNumber(minutes)}${unit}`;
    unit = '';
    return text;
  }).join(', ');
  return each && `${each.charAt(0).toUpperCase()}${each.slice(1)}.${servicesOverlap ? ' They overlap.' : ''}`;
}
function noteOf(middles: readonly StepMiddle[], servicesRead: boolean): string | null {
  const [whole, services] = [middles.find((m) => m.id === 'tool'), middles.find((m) => m.id === 'services')];
  if (!whole || whole.middle === null) return null;
  const note = `The middle of your last ${whole.of} evenings before this one, over all aircraft.`;
  if (!servicesRead || !services || services.of >= whole.of) return note;
  return `${note} Services at the stand and not told apart: ${services.of < MIDDLE_FROM ? `after ${MIDDLE_FROM} evenings where the services were read. ${services.of} so far.` : `of the ${services.of} evenings where the services were read.`}`;
}
/** The steps of one evening against their middles. The minutes and the middles are the core's (Insights/EveningAccount.cs, InsideParts.cs). */
export function stepsOf(account: Account, middles: readonly StepMiddle[]) {
  const middleOf = (id: string) => middles.find((m) => m.id === id)?.middle ?? null, all = account.steps, most = Math.max(1, ...all.flatMap((s) => (s.shown === null ? [] : [s.shown, middleOf(s.id) ?? 0])));
  return {
    rows: all.map(({ id, shown, reason }) => {
      const middle = shown === null ? null : middleOf(id), under = id !== 'services' ? null : shown !== null ? servicesSay(account) : whyNone(reason);
      return {
        id, name: STEP_NAMES[id] ?? PIECE_WORDS.unknown, ...(under && { under }), figure: shown === null ? CANT_TELL : `${formatNumber(shown)} min`,
        ...(middle !== null && { beside: `, the middle ${formatNumber(middle)}`, mark: middle / most }), ...(shown !== null && { bar: shown / most }),
      };
    }),
    note: noteOf(middles, all.some((s) => s.id === 'services' && s.shown !== null)),
  };
}

function lastOf({ evenings: { last }, today }: Insights) {
  if (!last) return { says: [words.none], steps: null, line: null };
  const shares = sharesOf(last.account), way = `from Dispatch at ${formatTime(last.start)} to off blocks at ${formatTime(last.pushback)}`;
  return {
    says: [`${dayName(last.date, today)}, ${way}.`], steps: stepsOf(last.account, last.middles),
    line: {
      said: `${lasted(last.minutes)}${shares && `: ${shares}`}.`, label: `Timeline ${way}: ${shares || lasted(last.minutes)}.`,
      pieces: last.pieces.map((p) => ({ word: pieceWord(p), minutes: p.to - p.from, figure: lasted(p.to - p.from), kind: p.kind })),
      marks: last.newPlanAt.map((at) => ({ at, word: lineWords.signs.mark, figure: `after ${lasted(at)}` })),
    },
  };
}

/** The numbers at the side: at most four steps, in minutes or in whole hours. */
export function ticksOf(most: number) {
  const step = [5, 10, 15, 20, 30, 60, 120, 240, 480].find((s) => most <= s * 4) ?? Math.ceil(most / 240) * 60;
  return Array.from({ length: Math.max(1, Math.ceil(most / step)) + 1 }, (_, i) => i * step).map((at) => ({ at, text: !at ? '0' : step < 60 ? `${at} min` : `${at / 60} h` }));
}

/** From so many flights on a middle is said. */
const TOLD_FROM = 5;
/** A chart is drawn from two evenings on. */
const isReady = ({ flights, evenings: { bars, median } }: Insights) => flights >= TOLD_FROM && bars.length >= 2 && median.value !== null;

/** Each evening as a point with the middle of the five up to it. */
export function dotsOf(evenings: readonly EveningOn[], today: string) {
  const ticks = ticksOf(Math.max(...evenings.map((e) => e.minutes)));
  return {
    title: `Dispatch to off blocks, last ${evenings.length}`, side: ticks, scale: { from: 0, to: ticks.at(-1)!.at },
    points: evenings.map(({ id, date, from, to, minutes, middle }) => {
      const name = [dayText(date, today), routeText(from, to)].filter(Boolean).join(', '), figure = blockText(minutes);
      return { id, value: minutes, inBand: true, name, figure, said: `${name}: ${figure}${middle === null ? '' : `, the middle of the last 5 is ${blockText(middle)}`}.`, usual: middle === null ? null : { value: middle, figure: blockText(middle) } };
    }),
  };
}
export const dotsLabel = (shown: number) => `Minutes from Dispatch to off blocks on ${plural(shown, 'evening')}, with the middle of the last 5`;

const OF = 'Dispatch to off blocks';
export interface EveningFigure { id: string; label: string; figure: string; unit: string; under: string }
/** The last ten evenings beside what is usual, the aim where the pilot has set it, and what changed. */
export function habitOf(view: Insights): { figures: EveningFigure[]; changed: string[] } {
  const { last10: { value, counted }, first10, told } = view.home.form.pushback, usual = view.last?.usual.measures.find((m) => m.id === 'pushback')?.usual, unit = 'min', ten = value === null ? null : Math.round(value);
  const aim = view.coaching.goals.some((g) => g.id === 'pushback' && g.chosen);
  return {
    figures: [
      ...(ten === null || counted < TOLD_FROM ? [] : told >= CHANGED_FROM && first10 !== null ? [{ id: 'tens', label: 'First ten and last ten', figure: `${formatNumber(first10)} and ${formatNumber(ten)}`, unit, under: `${OF}, the middle of each` }]
        : [{ id: 'ten', label: `Your last ${counted}`, figure: formatNumber(ten), unit, under: `${OF}, the middle` }]),
      ...(usual ? [{ id: 'usual', label: 'Your usual', figure: usual.from === usual.to ? formatNumber(usual.from) : `${formatNumber(usual.from)} to ${formatNumber(usual.to)}`, unit, under: `${usual.inside} of the ${usual.all} before the last flight` }] : []),
      ...(aim ? [{ id: 'aim', label: 'Your aim', figure: `up to ${EVENING_AIM}`, unit, under: ten === null ? '' : `${ten <= EVENING_AIM ? 'in' : 'outside'} your aim: ${formatNumber(ten)} min, last ${counted}` }] : []),
    ],
    changed: changedOf(view, 'evening'),
  };
}

function barsOf(view: Insights) {
  const { evenings: { bars, median }, today, logbook } = view, left = median.of - median.counted, { told, first10 } = view.home.form.pushback, first = told >= CHANGED_FROM ? first10 : null;
  if (!isReady(view)) { const missing = untold(median); return { title: 'Dispatch to off blocks', chart: null, says: [`A trend starts with your fifth flight and two evenings wayPoint knows enough about.${missing && ` ${missing}.`}`, words.fact] }; }
  const { title, ...chart } = dotsOf(bars.map(({ id, date, minutes, median: middle }) => { const row = logbook.find((r) => r.id === id); return { id, date, from: row?.from ?? null, to: row?.to ?? row?.landedAt ?? null, minutes, middle }; }), today);
  return {
    title, chart, says: [
      // The core takes the middle of the evenings that the chart shows, not of all.
      `The middle of your last ${bars.length} evenings is ${blockText(median.value!)}.${left ? ` ${plural(left, 'flight')} without a value.` : ''}${first === null ? '' : ` Your first ten evenings took about ${blockText(first)}.`}`, words.fact,
    ],
  };
}

/** The last evening leads, whatever was usual. */
function topOf(view: Insights) {
  const { last } = view.evenings, answer = answerIn(view, 'evening');
  if (!last) return { quiet: null, title: 'From Dispatch to off blocks', say: null };
  return { quiet: `Last evening, ${dayText(last.date, view.today)}`, title: `${lasted(last.minutes)} from Dispatch to off blocks`, say: answer && isAnswered(view, 'evening') ? answerSay(answer, view) : null };
}

function caughtOf({ evenings: { caught }, today }: Insights) {
  return {
    sub: caught.catches ? `Last 30 days: ${plural(caught.catches, 'catch', 'catches')} on ${plural(caught.days, 'evening')}.` : 'Last 30 days: nothing to report.',
    items: caught.items.map((item) => ({ ...caughtText(item), when: dayText(item.date, today) })),
  };
}

/** Null before the first recorded flight: an import has no evening. */
export function eveningsOf(view: Insights) {
  if (!view.flights) return null;
  return {
    top: topOf(view),
    last: { ...lastOf(view), how: { title: 'Evening timeline', measure: measuredBy(view, "From pressing Dispatch to off blocks, split by what was stored: wayPoint's own steps, waits for a tool until the flight was loaded, services at the stand, and your own time. The services overlap, so a minute counts once. Your own time is counted before a tool's wait when both run. Where wayPoint doesn't know what a minute was, it is called not told apart. The pushback itself comes after this time. It is inside taxi out.") } },
    bars: { ...barsOf(view), how: { title: 'Dispatch to off blocks', measure: measuredBy(view, 'Minutes from pressing Dispatch to off blocks, with the middle of the last 5. Your first ten evenings are named from 60 evenings on.') } },
    caught: { ...caughtOf(view), how: { title: 'Caught', measure: measuredBy(view, 'A check that found a difference before off blocks, and each newer plan that was read.') } },
  };
}
