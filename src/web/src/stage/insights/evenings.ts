// The evenings: how long it takes from Dispatch to off blocks, where the time of the last one went, and what the checks caught. The times and
// the median are the core's, the words are today's (insights.ts). None of it is a score, and nothing here praises or warns.
import { blockText, caughtText, dayName, dayText, PIECE_WORDS, plural, untold } from '../../insights.ts';
import type { Evening, Insights, Piece } from '../../state.ts';
import { formatNumber, formatTime } from '../../wire/format.ts';
import { measuredBy } from './measured.ts';

export const words = { last: 'Last evening', caught: 'What the checks caught', none: 'No flight from Dispatch to off blocks yet.' };
export const lineWords = { head: ['Part', 'Time'] as [string, string], signs: { ...PIECE_WORDS, mark: 'A newer plan read' } };
export const barWords = { head: ['Evening', 'Dispatch to off blocks'] as [string, string], bar: 'An evening', line: 'Your usual: the rolling median, last 5', none: 'Not yet: it needs five evenings' };

const STEPS = { book: 'Book', plan: 'Plan', file: 'File' };
/** wayPoint's own step by its name, where the recording holds it. Without one the words of the kind stand. */
export const pieceWord = ({ kind, step }: Pick<Piece, 'kind' | 'step'>) => (kind === 'waypoint' && step !== null && STEPS[step]) || PIECE_WORDS[kind];
/** A piece that was there never lasts "0 min". */
const lasted = (minutes: number) => (Math.round(minutes) < 1 ? 'under 1 min' : blockText(minutes));

const SHARES = [['tool', 'waiting for a tool'], ['pilot', 'of your own time'], ['waypoint', "of wayPoint's own steps"], ['unknown', 'not told apart']] as const;
/** In whole minutes that add up to the evening: what rounding down leaves goes to the shares that lost the most. */
function sharesOf({ pieces }: Evening): string {
  const all = SHARES.map(([kind, text]) => { const exact = pieces.filter((p) => p.kind === kind).reduce((n, p) => n + p.to - p.from, 0); return { text, exact, minutes: Math.floor(exact) }; });
  const left = Math.round(all.reduce((n, s) => n + s.exact, 0)) - all.reduce((n, s) => n + s.minutes, 0);
  for (const share of [...all].sort((a, b) => (b.exact - b.minutes) - (a.exact - a.minutes)).slice(0, left)) share.minutes++;
  return all.filter((s) => s.minutes).map((s) => `${formatNumber(s.minutes)} min ${s.text}`).join(', ');
}

function lastOf({ evenings: { last }, today }: Insights) {
  if (!last) return { says: [words.none], line: null };
  const shares = sharesOf(last), way = `from Dispatch at ${formatTime(last.start)} to off blocks at ${formatTime(last.pushback)}`;
  return {
    says: [`${dayName(last.date, today)}, ${way}.`, `${lasted(last.minutes)}${shares && `: ${shares}`}.`],
    line: {
      label: `Timeline ${way}: ${shares || lasted(last.minutes)}.`,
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

/** A median is said, and a chart drawn, from the fifth flight and two evenings on. */
const isReady = ({ flights, evenings: { bars, median } }: Insights) => flights >= 5 && bars.length >= 2 && median.value !== null;

function barsOf(view: Insights) {
  const { evenings: { bars, median }, today } = view, left = untold(median);
  if (!isReady(view)) return { title: 'Your evenings', chart: null, sub: `A trend starts with your fifth flight and two evenings that can be told.${left && ` ${left}.`}` };
  const usual = bars.at(-1)!.median, newest = bars.findIndex((b) => b.latest);
  return {
    title: `Your last ${bars.length} evenings`, sub: 'Minutes to off blocks, your usual as the line. A fact about your evenings, not part of any score.',
    chart: {
      label: `Minutes from Dispatch to off blocks for ${plural(bars.length, 'evening')}, as bars, with the rolling median.${usual === null ? '' : ` The rolling median is now ${blockText(usual)}.`}`,
      columns: bars.map((b, i) => ({ id: `e${i}`, name: dayText(b.date, today), foot: bars.length <= 12 || !i || i === bars.length - 1 ? dayText(b.date, today) : undefined, value: b.minutes, figure: blockText(b.minutes), line: b.median === null ? null : { value: b.median, figure: blockText(b.median) } })),
      ...(newest >= 0 && { marked: { id: `e${newest}`, text: dayName(bars[newest].date, today) } }),
      ticks: ticksOf(Math.max(...bars.map((b) => b.minutes))),
    },
  };
}

function topOf(view: Insights) {
  const { median, bars } = view.evenings, first = view.flights >= 20 ? view.home.form.pushback.first10 : null, left = median.of - median.counted;
  if (!isReady(view)) return { title: 'From Dispatch to off blocks', say: null, note: null };
  // The unit stands in the heading: it is left out only where both are minutes.
  const short = first !== null && Math.round(first) < 60 && Math.round(median.value!) < 60;
  return {
    title: `${blockText(median.value!)} from Dispatch to off blocks`, say: first === null ? null : `Your first ten evenings took about ${short ? Math.round(first) : blockText(first)}.`,
    // The core takes the median of the evenings that the chart shows, not of all.
    note: `Your median over your last ${bars.length} evenings.${left ? ` ${plural(left, 'flight')} without a value.` : ''}`,
  };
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
    last: { ...lastOf(view), how: { title: 'Evening timeline', measure: measuredBy(view, "From pressing Dispatch to off blocks, split by what was stored: wayPoint's own steps, waits for a tool until the flight was loaded, and your own time. Your own time is counted before a tool's wait when both run. What can't be told apart is called that.") } },
    bars: { ...barsOf(view), how: { title: 'Dispatch to off blocks', measure: measuredBy(view, 'Minutes from pressing Dispatch to off blocks, with the rolling median of the last 5.') } },
    caught: { ...caughtOf(view), how: { title: 'Caught', measure: measuredBy(view, 'A check that found a difference before off blocks, and each newer plan that was read.') } },
  };
}
