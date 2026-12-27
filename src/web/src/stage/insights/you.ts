// The tab You: the pilot's own flights as figures, charts and firsts. The counts, medians and milestones are the core's; here they become
// figures and sentences. What was only brought in says so wherever it counts, and is never a landing or block time. The text of a chart's
// name has a # for the count of what is shown.
import { blockText, dayText, hoursText, MUTE_LABELS, milestoneText, monthWord, numberText, plural, rateTrend, RUN_RULE, shareText, untold } from '../../insights.ts';
import type { Question } from '../../book.ts';
import type { Band, Insights, LogRow, MuteTopic } from '../../state.ts';
import { say } from '../../wire/names.ts';
import type { NameOf } from '../logbook.ts';
import { hasPage } from './answers.ts';
import { everyLanding } from './everyLanding.ts';
import { NOT_WORKED_OUT } from './focus.ts';
import { hardFrom, sidesFor } from './last20.ts';
import { measuredBy } from './measured.ts';
import { G_METHOD, GOOD, limitSay, touchOf } from './touch.ts';
import { showOf, wayTo, type Shown, type Way } from './ways.ts';
import { MONTH_NAMES as MONTHS } from './conditions.ts';
import { marksOf, storyOf } from './year.ts';

export type Measure = ReturnType<typeof measuredBy>;
interface How { title: string; measure: Measure }
export interface Figure { id: string; label: string; figure?: string; ways?: Way[]; unit?: string; sign?: string; note?: string; how: How; /** It counts only what was brought in. */ imported?: true; /** The question whose page has all of it. */ asks?: { id: Question; range: 'all'; text: string } }

export const words = {
  close: 'Close', landings: 'Every landing', scores: 'Your scores', calendar: 'When you flew', hours: 'Your usual hours', months: 'Block hours by month', milestones: 'Milestones', muted: 'Muted notes',
  noMuted: 'None.', on: 'Turn on', lost: "wayPoint isn't answering. Nothing was changed.",
};
const NONE = 'Not recorded', LAST = 10, FIRST = 5;
const list = (...parts: (string | false | null | undefined)[]) => parts.filter(Boolean).join(', ') || undefined;
const limits = (view: Insights) => view.types.map((t) => limitSay(t.name ?? 'Type not told', t.limit)).join(' ');

// ---- The top

/** The flights, their hours and the airports in one sentence each. Only recorded flights count: what was filed and brought in is said beside them. */
export function topOf(view: Insights) {
  const { you, imported, today } = view, { value: block } = you.blockMinutes, filed = imported?.airports ?? 0, flown = you.airports - filed, lately = hoursText(you.latelyMinutes), without = you.blockMinutes.of - you.blockMinutes.counted;
  return {
    when: you.since && `Since ${dayText(you.since, today)}`,
    title: block === null ? plural(view.flights, 'flight') : `${plural(view.flights, 'flight')}, ${plural(Math.round(block / 60), 'block hour')}`,
    say: filed ? say(flown ? `${plural(flown, 'airport')}, and ${filed} more only filed, imported from {network}.` : `${plural(filed, 'airport')} only filed, imported from {network}.`) : flown ? `${plural(flown, 'airport')}.` : null,
    note: list(imported ? say(`${imported.online.online} of ${imported.online.of} online, ${imported.sessions} of them imported from {network}`) : you.online > 0 && `${you.online} online`, you.scenarioUnknown > 0 && `${you.scenarioUnknown} not recorded`) ?? null,
    hours: view.flights ? list(block === null ? 'Block time not recorded' : lately !== '0' && `${plural(Math.round(you.latelyMinutes / 60), 'block hour')} since ${dayText(you.latelySince, today)}`, block !== null && without > 0 && `${plural(without, 'flight')} without a block time`) ?? null : null,
    how: { title: 'Flights', measure: measuredBy(view, LOGBOOK, { imported: true }) },
  };
}
const LOGBOOK = 'Counted from your own logbook. Hours are block time, off blocks to on blocks.';

/** The word of the median: no landing has it, so where the types differ in when a landing is hard, and it matters, there is none. */
function wordOf(value: number, view: Insights): string | null {
  if (value < GOOD.from) return 'soft';
  if (value <= GOOD.to) return 'good';
  const from = view.logbook.slice(0, LAST).filter((r) => r.g !== null).map((r) => view.types.find((t) => t.key === (r.aircraft ?? ''))?.limit.g);
  if (from.some((g) => g === undefined)) return null;
  return from.every((g) => value < g!) ? 'firm' : from.every((g) => value >= g!) ? 'hard' : null;
}

/** The median G with its word, and the median rate beside it. Without a G the rate leads, with where it stands in the band. */
function landingFigures(view: Insights): Figure[] {
  const { last10, first10 } = view.home.form.touchdown, { rate } = view.you, medianRate = rate.last10.value, trend = rateTrend(medianRate, rate.first10);
  const rateNote = list(medianRate !== null && (trend ? `the median; ${trend}` : `the median of ${plural(rate.last10.counted, 'landing')}`), untold(rate.last10));
  const byRate = { id: 'rate', how: { title: 'Landing rate, last 10', measure: measuredBy(view, 'The median of the vertical speed at main wheel contact over your last 10 landings.') } };
  const rateFigure = medianRate === null ? { sign: view.withoutValues ? NOT_WORKED_OUT : NONE } : { figure: numberText(medianRate), unit: 'ft/min' };
  if (last10.value === null) {
    const touch = touchOf({ g: null, word: null, rate: medianRate }, view.band);
    return [{ ...byRate, label: 'Landing, last 10', ...rateFigure, ...touchdown(view), ...(touch && { note: [`${touch.word[0].toUpperCase()}${touch.word.slice(1)}, G not recorded`, rateNote].filter(Boolean).join('. ') }) }];
  }
  const shown = last10.value.toFixed(2), word = wordOf(Number(shown), view);
  return [{
    id: 'g', ...touchdown(view), label: 'Landing, last 10', figure: shown, unit: word ? `G, ${word}` : 'G',
    note: list(first10 === null ? `the median of ${plural(last10.counted, 'landing')}` : `the median; it was ${first10.toFixed(2)} over your first 10`, untold(last10)),
    how: { title: 'Landing, last 10', measure: measuredBy(view, `The median of the G at touchdown over your last 10 landings. ${G_METHOD} ${limits(view)}`.trim()) },
  }, { ...byRate, label: 'Rate, last 10', ...rateFigure, note: rateNote }];
}

/** Only while the question has a page. */
const touchdown = (view: Insights) => (hasPage(view, 'landing') ? { asks: { id: 'landing' as const, range: 'all' as const, text: 'All landings' } } : {});
const approaches = (view: Insights) => (hasPage(view, 'stable') ? { asks: { id: 'stable' as const, range: 'all' as const, text: 'All approaches' } } : {});

/** The figures under the sentence. Before the first recorded flight only what counts an import is there. */
export function figuresOf(view: Insights): Figure[] {
  const { you, imported } = view, flew = view.flights > 0, { stable } = you;
  return [
    ...(imported ? [{
      id: 'online', label: say('On {network}'), figure: hoursText(imported.onlineMinutes), unit: 'h, imported', note: 'not block time', imported: true as const,
      how: { title: 'Online hours', measure: measuredBy(view, say(`The time connected of the sessions imported from {network}, without those wayPoint recorded as flights. Method ${imported.method}.`), { imported: true }) },
    }] : []),
    ...(flew ? [...landingFigures(view), {
      id: 'stable', ...approaches(view), label: 'Stable by 1,000 ft', ...(stable.judged ? { figure: `${stable.stable} of ${stable.judged}`, ways: [...wayTo(you.sets, 'stable.stable', stable.stable), ...wayTo(you.sets, 'stable.judged', stable.judged, `${stable.stable} of `)] } : { sign: view.withoutValues ? NOT_WORKED_OUT : shareText(stable) }),
      note: `of your last approaches${stable.cantTell && (stable.judged || !view.withoutValues) ? `; ${stable.cantTell} not judged` : ''}`,
      how: { title: 'Stable by 1,000 ft', measure: measuredBy(view, 'Each approach is judged at 1,000 ft and at 500 ft above your touchdown point: speed by its trend, sink rate, configuration, path.') },
    }] : []),
  ];
}

/** Said where a best score or a median goes over landings of both kinds, and only there. */
const TWO_KINDS = 'Before 1.0.16 the place on the runway did not count in the landing score.';

// ---- Every landing

interface Told { value: number; figure: string }
export interface Dot { id: string; value: number | null; other?: boolean; inBand: boolean; name: string; figure: string; said: string; also?: string | null; usual: Told | null; best: boolean; month?: string }

const middle = (values: readonly number[]) => { const v = [...values].sort((a, b) => a - b); return (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2; };
/** As the core does it for the rates: the median of the last ten that were recorded, from the fifth on. */
export function rolling(values: readonly (number | null)[]): (number | null)[] {
  const told: number[] = [];
  return values.map((v) => { if (v === null) return null; told.push(v); return told.length < FIRST ? null : middle(told.slice(-LAST)); });
}

const rateGoal = ({ coaching }: Insights): Band | null => { const goal = coaching.goals.find((g) => g.id === 'rate'); return goal?.from != null && goal.to != null ? { from: goal.from, to: goal.to } : null; };
const same = (a: Band, b: Band) => a.from === b.from && a.to === b.to;
const bandText = ({ from, to }: Band) => `${numberText(from)} to ${numberText(to)} ft/min`;

function dotsOf(rows: readonly LogRow[], view: Insights, byG: boolean): Dot[] {
  const values = rows.map((r) => (byG ? (r.word === null ? null : r.g) : r.rate)), usual = view.withoutValues ? values.map(() => null) : rolling(values), figure = (v: number) => (byG ? `${v.toFixed(2)} G` : `${numberText(v)} ft/min`);
  const best = view.you.trend.points.find((p) => p.best)?.id;
  return rows.map((row, i) => {
    const touch = touchOf(byG ? row : { g: null, word: null, rate: row.rate }, view.band), name = dayText(row.date, view.today), said = touch && `${touch.figure} ${touch.unit}`, other = byG && touch?.by === 'rate', median = usual[i];
    return {
      id: row.id, value: values[i], ...(other && { other }), inBand: !!touch?.held, name, figure: said ?? NONE, ...(byG && { also: other ? said : touch?.rate ?? null }),
      said: touch ? `${name}: ${[said, touch.word, touch.rate, other && 'G not recorded'].filter(Boolean).join(', ')}.` : `${name}: the landing was not recorded.`,
      usual: median === null ? null : { value: median, figure: figure(median) }, best: row.id === best, ...(row.date.slice(0, 7) !== rows[i - 1]?.date.slice(0, 7) && { month: monthWord(row.date) }),
    };
  });
}

/** The words of the drawing: on the scale of G, or on that of the rate for a logbook without G. */
const common = { usual: 'Usual, last 10', none: 'Not yet', bestWord: 'best landing score' };
function chartOf(rows: readonly LogRow[], view: Insights, byG: boolean) {
  const { band } = view, asked = rateGoal(view), goal = asked && !same(asked, band) ? asked : null, signs = { none: 'not recorded', newest: 'the newest', usual: 'your usual, last 10', best: 'your best landing score' };
  if (!byG) return {
    ...common, label: 'Landing rate of every landing, # in all', head: ['Day', 'Landing rate'] as [string, string], band, scale: { from: 0, to: 400 }, side: [0, 200, 400].map((at) => ({ at, text: `${at}` })), lines: true, ...(goal && { goal }),
    signs: { ...signs, in: 'in your band', out: 'outside your band', band: 'your band', ...(goal && { goal: 'your goal' }) },
  };
  const mixed = rows.some((r) => touchOf(r, band)?.by === 'rate'), hard = rows.some((r) => r.word === 'hard');
  return {
    ...common, label: 'G at touchdown of every landing, # in all', head: ['Day', 'G at touchdown'] as [string, string], band: GOOD, scale: { from: 1.05, to: 1.7 }, side: sidesFor(hardFrom(rows, view)), other: { name: 'ft/min' }, also: { name: 'Landing rate', none: NONE },
    signs: { ...signs, in: mixed ? 'soft, good or in your band' : 'soft or good', out: mixed ? (hard ? 'firm, hard or outside your band' : 'firm or outside your band') : hard ? 'firm or hard' : 'firm' },
  };
}

export function landingsOf(view: Insights) {
  const { you, band } = view, rows = [...view.logbook].reverse(), onG = rows.filter((r) => r.g !== null && r.word !== null).length, recorded = rows.filter((r) => touchOf(r, band)).length;
  const byG = onG >= 2 || you.trend.points.length < 2, goal = rateGoal(view), { rangeFrom, rangeTo } = you.rate, without = you.trend.of - you.trend.points.length;
  const ready = view.flights >= FIRST && recorded >= 2, points = ready ? dotsOf(rows, view, byG) : [];
  return {
    sub: !ready ? null : byG ? 'G at touchdown, a dot for each.' : 'Landing rate, a dot for each. G was not recorded.',
    chart: ready ? { ...chartOf(rows, view, byG), points, first: [...points].reverse().find((p) => p.value !== null || p.other)!.id } : null,
    empty: 'A trend starts with your fifth flight and two landings that can be told.',
    notes: [
      `Your band is ${bandText(band)}. Anywhere in it is fine; softer is not better.`,
      ...(goal ? [same(goal, band) ? 'Your goal is the same band.' : `Your goal is ${bandText(goal)}.`] : []),
      ...(rangeFrom !== null && rangeTo !== null ? [`Your own range: ${bandText({ from: rangeFrom, to: rangeTo })}, the middle half of your last 20.`] : []),
      ...(without > 0 && !view.withoutValues ? [`${plural(without, 'landing')} without a landing rate.`] : []),
      ...(you.trend.bestMixed && points.some((p) => p.best) ? [TWO_KINDS] : []),
    ],
    how: {
      title: words.landings,
      measure: measuredBy(view, `One dot per landing. The line is the rolling median of the last 10, from the fifth landing. ${G_METHOD} ${limits(view)} The landing rate is the vertical speed at main wheel contact, and your band is ${bandText(band)}.`.replace(/ {2,}/g, ' '), { age: plural(recorded, 'landing') }),
    },
  };
}

// ---- Your scores

export function scoresOf(view: Insights) {
  const { scores } = view.home, ready = view.flights >= FIRST && scores.filter((s) => s.landing !== null).length >= 2;
  const points = scores.map((row) => {
    const name = dayText(row.date, view.today), flight = row.flight === null ? 'no flight score' : `flight score ${row.flight}`;
    return {
      id: row.id, name, value: row.landing, inBand: true, figure: row.landing === null ? 'No score' : `${row.landing}`, said: `${name}: ${row.landing === null ? 'no landing score' : `landing score ${row.landing}`}, ${flight}.`,
      usual: row.median === null ? null : { value: row.median, figure: numberText(row.median) }, second: row.flight === null ? null : { value: row.flight, figure: `${row.flight}` },
    };
  });
  return {
    sub: ready ? `Your last ${plural(scores.length, 'flight')}. Each score comes from its parts; open a flight to see them.${view.home.scoresMixed ? ` ${TWO_KINDS}` : ''}` : 'A score starts with your fourth flight on a type. Until then, the parts.',
    chart: ready ? {
      label: 'Landing score and flight score of your last # flights', head: ['Day', 'Landing score'] as [string, string], scale: { from: 50, to: 100 }, side: [100, 80, 60].map((at) => ({ at, text: `${at}` })), lines: true, usual: 'Usual, last 5', second: 'Flight score', none: 'No score',
      signs: { line: 'landing score', newest: 'the last flight', second: 'flight score', usual: 'usual landing score, last 5', none: 'no score' }, points, first: [...points].reverse().find((p) => p.value !== null)!.id,
    } : null,
    empty: view.flights < FIRST ? `Trends after 5 flights. You have ${view.flights}.` : 'Scores start with your fourth flight on a type.',
    how: { title: 'Scores', measure: measuredBy(view, 'The landing score and the flight score of each flight, with the rolling median of the last 5. Flights without a score are not drawn.', { footer: true }) },
  };
}

// ---- When you flew

const DAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];
const SESSIONS = ' Sessions imported from {network} count here too.';

export function calendarOf(view: Insights) {
  const { calendar } = view.you, brought = view.imported !== null;
  return {
    sub: `${plural(calendar.days.length, 'day')} with a flight in the last year${brought ? ', imported sessions included' : ''}.`,
    chart: {
      label: `Days with a flight${brought ? ' or an imported session' : ''}: #`, from: calendar.from, to: calendar.to, weekdays: DAYS, months: MONTHS.map((m) => m.slice(0, 3)), head: ['Day', 'Flown'] as [string, string],
      days: calendar.days.map(({ sets: _, ...d }) => ({ ...d, name: dayText(d.date, calendar.to), held: list(d.flights > 0 && plural(d.flights, 'flight'), d.imported > 0 && say(`${plural(d.imported, 'session')} imported from {network}`))! })),
      signs: { flown: 'a day you flew', imported: 'an imported session', both: 'both on one day', more: 'two or more' },
    },
    shown: Object.fromEntries(calendar.days.map((d) => [d.date, showOf(d.sets, d.flights)])) as Record<string, Shown[]>,
    how: { title: 'Calendar', measure: measuredBy(view, `One square per day, filled on a day you flew, with a dot for two flights.${brought ? say(SESSIONS) : ''}`, { imported: true }) },
  };
}

// ---- Your usual hours

type Cell = Insights['you']['hours']['cells'][number];
const clock = (hour: number) => String(hour).padStart(2, '0');
const sumOf = (cells: readonly Cell[]) => cells.reduce((sum, c) => ({ flights: sum.flights + c.flights, imported: sum.imported + c.imported }), { flights: 0, imported: 0 });

/** The two hours most flights were started in: of five or more with a Start, and only where no other two hours have as many. */
export function usualHour({ cells }: Insights['you']['hours']): number | null {
  const by = new Map<number, number>();
  for (const c of cells) by.set(c.hour, (by.get(c.hour) ?? 0) + c.flights);
  const [first, second] = [...by].sort((a, b) => b[1] - a[1]), all = [...by.values()].reduce((a, b) => a + b, 0);
  return all >= FIRST && first[1] > (second?.[1] ?? 0) ? first[0] : null;
}

export function hoursOf(view: Insights) {
  const { hours } = view.you, usual = usualHour(hours), brought = hours.cells.some((c) => c.imported > 0);
  const column = (id: string, name: string, foot: string, cells: readonly Cell[]) => {
    const { flights, imported } = sumOf(cells), all = flights + imported;
    return {
      id, name, foot, value: all, figure: String(all), ...(all > 0 && { over: String(all) }),
      ...(brought && { parts: [{ value: flights, figure: String(flights) }, { value: imported, figure: String(imported) }] }),
    };
  };
  const from = Array.from({ length: Math.ceil((hours.lastHour - hours.firstHour) / 2) }, (_, i) => hours.firstHour + i * 2), stack = brought ? { series: ['flights', 'imported sessions'] } : {};
  // Two hours stand in one column, and a set has one: each has its own way.
  const shown = Object.fromEntries([
    ...from.map((hour) => [`h${hour}`, (hours.byHour ?? []).filter((h) => h.at >= hour && h.at < hour + 2).flatMap((h) => showOf(h.sets, h.flights, ` from ${clock(h.at)}:00`))]),
    ...(hours.byWeekday ?? []).map((d) => [`d${d.at}`, showOf(d.sets, d.flights)]),
  ]) as Record<string, Shown[]>;
  return {
    shown, first: { hour: `h${usual ?? from.find((hour) => hours.cells.some((c) => c.hour === hour)) ?? 0}`, day: `d${DAYS.findIndex((_, day) => hours.cells.some((c) => c.weekday === day))}` },
    sub: usual === null ? null : `You mostly start at about ${clock(usual + 1)}:00 local.`,
    none: hours.cells.length ? null : 'No flight was started with Dispatch.',
    byHour: {
      label: 'Flights by local hour of Dispatch', head: ['Hours', 'Flights'] as [string, string], ...stack, ...(usual !== null && !brought && { marked: { id: `h${usual}` } }),
      columns: from.map((hour) => column(`h${hour}`, `${clock(hour)} to ${clock(hour + 2)}`, clock(hour), hours.cells.filter((c) => c.hour === hour))),
    },
    byDay: { label: 'Flights by weekday of Dispatch', head: ['Weekday', 'Flights'] as [string, string], ...stack, keyless: true, columns: DAYS.map((name, day) => column(`d${day}`, name, name, hours.cells.filter((c) => c.weekday === day))) },
    note: `Flights by local hour of Dispatch and by weekday${brought ? ', imported sessions by the hour they began' : ''}, in two hour blocks.${hours.noStart ? ` ${plural(hours.noStart, 'flight')} without a Dispatch time.` : ''}`,
    how: { title: 'Usual hours', measure: measuredBy(view, `Flights counted by weekday and by the local hour you pressed Dispatch.${view.imported ? say(SESSIONS) : ''}`, { imported: true }) },
  };
}

// ---- Hours by month

export function monthsOf(view: Insights) {
  const { byAircraft: { months, series }, blockMinutes } = view.you, without = blockMinutes.of - blockMinutes.counted;
  const amount = (minutes: number) => ({ value: minutes / 60, figure: minutes > 0 ? blockText(minutes) : 'None' });
  return {
    sub: 'Block hours per month.',
    chart: blockMinutes.counted >= 2 ? {
      label: 'Block hours per month over the last 12 months, by aircraft type', head: ['Month', 'Block time'] as [string, string], series: series.map((s) => (s.other ? 'Other types' : s.name ?? 'Type not told')),
      columns: months.map((month, i) => {
        const all = series.reduce((sum, s) => sum + s.minutes[i], 0), whole = hoursText(all);
        return { id: month, name: `${monthWord(month)} ${month.slice(0, 4)}`, foot: monthWord(month), ...amount(all), ...(whole !== '0' && { over: whole }), parts: series.map((s) => amount(s.minutes[i])) };
      }),
    } : null,
    empty: 'A chart starts with two flights whose block time can be told.',
    note: without ? `${plural(without, 'flight')} in your logbook ${without === 1 ? 'has' : 'have'} no block time that can be told.` : null,
    how: { title: words.months, measure: measuredBy(view, 'Block hours per month, off blocks to on blocks, split by aircraft type.') },
  };
}

// ---- Milestones, and the notes that are muted

/** The newest of them stand there; one of the others for each airport and type would make a long list. */
const NEWEST = 6;
export function milestonesOf(view: Insights) {
  const { milestones, next } = view.you;
  return {
    sub: `Firsts, streaks and round numbers, from your own logbook.${view.you.trend.bestMixed && milestones.some((m) => m.kind === 'bestScore') ? ` ${TWO_KINDS}` : ''}`,
    rows: milestones.map((m, i) => { const { icon, name, when } = milestoneText(m, view.today); return { id: `${m.kind} ${m.date} ${i}`, icon: icon === 'star' ? 'award' : icon, name, when }; }),
    next: next ? { id: 'next', icon: 'timer', name: plural(next.hours, 'hour'), when: `${plural(next.toGo, 'hour')} to go` } : null,
    few: milestones.length > NEWEST + 1 ? { count: NEWEST, all: `Show all ${milestones.length}` } : null,
    how: { title: words.milestones, measure: measuredBy(view, `Firsts, streaks and round numbers from your own logbook. A first is the first with wayPoint: what you flew before it doesn't count. ${RUN_RULE}`) },
  };
}

export interface MutedNote { topic: MuteTopic; name: string; until: string }
export const mutedOf = ({ coaching, today }: Insights): MutedNote[] => coaching.muted.map(({ topic, until }) => ({ topic, name: MUTE_LABELS[topic], until: until ? `Until ${dayText(until, today)}` : 'For good' }));
/** Said once a note is on again: its row is gone then. */
export const onAgain = (topic: MuteTopic) => `${MUTE_LABELS[topic]} are on again.`;

/** All of the tab but the names of the airports. `flown`: null before the first recorded flight, where only what counts an import is drawn. */
export const youOf = (view: Insights, nameOf: NameOf) => ({
  top: topOf(view), story: storyOf(view, nameOf), marks: marksOf(view), figures: figuresOf(view), calendar: calendarOf(view), hours: hoursOf(view),
  flown: view.flights > 0 ? { landings: everyLanding ? landingsOf(view) : null, scores: scoresOf(view), months: monthsOf(view), milestones: milestonesOf(view), muted: mutedOf(view) } : null,
});
export type You = ReturnType<typeof youOf>;
