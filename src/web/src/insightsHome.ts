// What the Insights home page shows of the pilot's own flights. The verdicts are the core's; nothing is judged here.
import type { Debrief, DebriefPlan, Figure, Insights, LogRow, Note, NoteTopic, PartId, Score } from './state.ts';
import { blockText, dayName, numberText, plural, untold } from './insights.ts';
import { altitudeText, formatNumber, isOnline, networkOf } from './viewModel.ts';

const metric = (d: Debrief, key: string) => d.metrics[key]?.value ?? null;

// ---- The last flight

export const PARTS: Partial<Record<PartId, string>> = {
  stable: 'Stable at the gates', touchdown: 'Touchdown', attitude: 'Pitch and bank', aiming: 'Touchdown point',
};
export const NO_RUNWAY = 'Not measured yet: wayPoint has no runway data';

export interface RingPart { name: string; points: number; max: number; lost: boolean; length: number; filled: number; offset: number }
const AROUND = 2 * Math.PI * 42, GAP = 5;

/** The score's counted parts as pieces of a ring, as long as they weigh. */
export function ring(score: Score): RingPart[] {
  const counted = score.parts.filter((p) => p.points !== null);
  const all = counted.reduce((n, p) => n + p.max, 0);
  let offset = 0;
  return counted.map((p) => {
    const points = p.points!, share = (p.max / all) * AROUND;
    const length = Math.max(0, share - (counted.length > 1 ? GAP : 0));
    const part = { name: PARTS[p.id] ?? p.id, points, max: p.max, lost: points < p.max, length, filled: length * Math.min(1, Math.max(0, points / p.max)), offset };
    offset += share;
    return part;
  });
}

/** The parts that could not be measured; the centreline goes with the touchdown point. */
export const notMeasured = (score: Score) => score.parts.filter((p) => p.points === null && p.id !== 'centreline').map((p) => {
  const runway = p.reason === 'noRunwayData';
  return { name: PARTS[p.id] ?? p.id, why: runway ? 'not measured yet' : 'not recorded', full: runway ? NO_RUNWAY : 'Not recorded' };
});

export interface Answer {
  name: string; value: string | null; unit?: string; words?: boolean; flag: string | null; tone: 'ok' | 'try' | null;
  /** What stands there without a value. */
  none: string;
}

/** The first clause of one of the core's lines, without the name it starts with. */
function clause(line: string | null | undefined, name: string): string | null {
  return line?.startsWith(`${name} `) ? line.slice(name.length + 1).split(/[,.](?:\s|$)/)[0] : null;
}

export function answers(d: Debrief): Answer[] {
  const rate = metric(d, 'landing.rate'), air = metric(d, 'flight.airTime');
  const landing = rate === null ? null : clause(d.words?.landing, 'Landing');
  const word = d.figures.touchdown?.word;
  const time = air === null ? null : clause(d.words?.airTime, 'Air time');
  const [high, low] = [1000, 500].map((feet) => d.gates.find((g) => g.feet === feet)?.stable ?? null);
  const stable: Pick<Answer, 'value' | 'flag' | 'tone'> = high === true
    ? low === false ? { value: '1,000 ft', flag: 'no longer at 500 ft', tone: 'try' }
      : low === null ? { value: '1,000 ft', flag: '500 ft not judged', tone: null } : { value: '1,000 ft', flag: 'stable from there', tone: 'ok' }
    : low === true ? { value: '500 ft', flag: high === null ? '1,000 ft not judged' : 'not yet stable at 1,000 ft', tone: high === null ? null : 'try' }
      : high === false || low === false ? { value: 'Not yet', flag: `not yet stable at ${low === false ? '500' : '1,000'} ft`, tone: 'try' }
        : { value: null, flag: null, tone: null };
  const minutes = air === null ? 0 : Math.round(air);
  return [
    { name: 'Landing', value: rate === null ? null : numberText(rate), unit: 'ft/min', flag: landing, tone: landing?.startsWith('in ') && word !== 'firm' && word !== 'hard' ? 'ok' : null, none: 'Not recorded' },
    { name: 'Stable', words: true, ...stable, none: 'Not judged' },
    {
      name: 'Air time', value: air === null ? null : `${Math.floor(minutes / 60)}:${String(minutes % 60).padStart(2, '0')}`, unit: 'h',
      flag: time, tone: time === 'as planned' ? 'ok' : null, none: 'Not recorded',
    },
  ];
}

type Node = [minute: number, feet: number];
/** `side`: which side of its line the words stand. */
export interface Mark { name: string; at: number; note: string | null; side: 'left' | 'right' }
export interface FlownProfile { flown: string[]; area: string[]; plan: string | null; marks: Mark[]; keyInCorner: boolean; level: string; label: string }

const line = (nodes: string[]) => `M${nodes.join(' L')}`;

export function planNodes(plan: DebriefPlan): Node[] {
  const fixes = plan.fixes.flatMap((f): Node[] => (f.minutesFromTakeOff !== null && f.altitudeFt !== null ? [[f.minutesFromTakeOff, f.altitudeFt]] : []));
  if (fixes.length < 2) return [];
  const nodes: Node[] = fixes[0][0] > 0 ? [[0, 0], ...fixes] : fixes;
  const air = plan.durations.airMin;
  return air !== null && air > nodes.at(-1)![0] ? [...nodes, [air, 0]] : nodes;
}

export function against(flown: number | null, planned: number | null): string | null {
  if (flown === null || planned === null) return null;
  const off = Math.round(flown - planned);
  return off === 0 ? 'as planned' : `${Math.abs(off)} min ${off > 0 ? 'later' : 'sooner'}`;
}

/** Height over the time in the air, from take-off to landing, over the plan's from its own take-off. */
export function flownProfile(d: Debrief): FlownProfile | null {
  const { takeOffAt, landedAt } = d.figures;
  if (!takeOffAt || !landedAt) return null;
  const start = Date.parse(takeOffAt), end = Date.parse(landedAt);
  if (!(end > start)) return null;
  const minute = (at: string) => (Date.parse(at) - start) / 60_000;
  const field = d.profile.points.find((p) => p.altitudeFt !== null && p.heightFt !== null);
  const ground = field ? field.altitudeFt! - field.heightFt! : 0;
  const parts: Node[][] = [[]];
  for (const p of d.profile.points) {
    const at = Date.parse(p.at);
    if (at < start || at > end) continue;
    // An unknown height ends a part, as a gap does.
    if (p.heightFt === null) { parts.push([]); continue; }
    const last = parts.at(-1)!.at(-1);
    if (last && d.profile.gaps.some((g) => minute(g.from) >= last[0] && minute(g.to) <= minute(p.at))) parts.push([]);
    parts.at(-1)!.push([minute(p.at), p.heightFt]);
  }
  const flown = parts.filter((part) => part.length > 1);
  if (!flown.length) return null;
  const plan = d.plan ? planNodes(d.plan).map(([m, feet]): Node => [m, Math.max(0, feet - ground)]) : [];
  const total = Math.max((end - start) / 60_000, ...plan.map(([m]) => m));
  const top = Math.max(1, ...[...flown.flat(), ...plan].map(([, feet]) => feet));
  const x = (m: number) => (Math.max(0, m) / total) * 100;
  const place = ([m, feet]: Node) => `${x(m).toFixed(2)} ${(100 - (Math.max(0, feet) / top) * 90).toFixed(2)}`;
  const lines = flown.map((part) => part.map(place));
  // On a short level part the words stand outside it where there is room, so the two don't meet.
  const [climb, descent] = [d.topOfClimbAt, d.topOfDescentAt].map((at) => (at === null ? null : x(minute(at))));
  const short = climb !== null && descent !== null && descent - climb < 60;
  const mark = (name: string, at: number | null, key: string, side: Mark['side']): Mark[] => (at === null || at > 100 ? []
    : [{ name, at, side, note: against(metric(d, key), metric(d, `${key}Plan`)) }]);
  const marks = [...mark('Top of climb', climb, 'flight.topOfClimb', short && climb >= 23 ? 'left' : 'right'),
    ...mark('Top of descent', descent, 'flight.topOfDescent', short && descent <= 77 ? 'right' : 'left')];
  const flew = d.flownLevelFt == null ? null : altitudeText(d.flownLevelFt, d.flownLevelFt);
  const level = [flew && [flew.text, flew.unit].filter(Boolean).join(' '), d.figures.distanceNm !== null && `${formatNumber(d.figures.distanceNm)} nm`].filter(Boolean).join(' · ');
  const planned = plan.length > 1;
  return {
    flown: lines.map(line),
    area: lines.map((nodes) => `${line(nodes)} L${nodes.at(-1)!.split(' ')[0]} 100 L${nodes[0].split(' ')[0]} 100 Z`),
    plan: planned ? line(plan.map(place)) : null,
    marks, level, keyInCorner: short,
    label: `${[planned ? 'The flown profile over the plan' : 'The flown profile', level,
      ...marks.map((m) => `${m.name.toLowerCase()}${m.note ? ` ${m.note}${m.note === 'as planned' ? '' : ' than planned'}` : ''}`)].filter(Boolean).join(', ')}.`,
  };
}

/** "Last night · XMP139 · XTRI XX-QAC · on VATSIM" */
export const kicker = (row: LogRow, d: Debrief | null, today: string) => [
  dayName(row.date, today), row.callsign, [row.aircraft, row.registration].filter(Boolean).join(' '), isOnline(d?.start?.scenario) && `on ${networkOf(d?.start?.scenario)}`,
].filter(Boolean).join(' · ');

/** The debrief's notes in a few words: the debrief has them in full. */
const NOTES: Record<NoteTopic, (note: Note) => string> = {
  goAround: () => 'A go-around is a good decision, not a failure.',
  stableBoth: (n) => (n.count === null ? 'Stable at both gates.' : `Stable at both gates, ${n.count} in a row now.`),
  // The core sends this run only for a landing without a G: beside one with a G stands the run by the G alone.
  inBand: (n) => (n.history === 'streak' ? `${n.count} landings in a row in your band.` : 'Landing in your band.'),
  slowEarlier: () => 'Slow a little earlier, before the glide path.',
  descentLate: () => 'Start down at the planned point.',
};

/** At most one good line and one to try. */
export const homeNotes = (d: Debrief) => (['good', 'try'] as const).flatMap((kind) => {
  const note = d.notes.find((n) => n.kind === kind);
  return note ? [{ kind, text: NOTES[note.topic](note) }] : [];
});

// ---- The form

export interface Tape { zoneFrom: number; zoneTo: number; now: number; then: number | null }
export interface FormLine {
  id: string; icon: string; name: string; before: string; value: string; after: string; was: string | null;
  /** Null where nothing of it was recorded. */
  tape: Tape | null;
  word: { icon: string; text: string; quiet?: boolean } | null; label: string;
}

interface Scale { at: (v: number) => number; aim: [number, number] }
const clamp = (n: number) => Math.min(100, Math.max(0, n));
/** Less is better, so the least is on the right. */
const less = (most: number, aim: number): Scale => ({ at: (v) => clamp(100 - (v / most) * 100), aim: [clamp(100 - (aim / most) * 100), 100] });

interface FormWords {
  before: string; after: string; value: (v: number) => string; was: (v: number) => string;
  better: string; worse: string;
  /** A smaller change than this is none. */
  least: number; moreIsBetter?: boolean;
}

function formLine(id: string, icon: string, name: string, last: Figure, first: number | null, scale: Scale, words: FormWords): FormLine {
  const base = { id, icon, name, before: words.before };
  if (last.value === null) return { ...base, before: name, value: '', after: 'not recorded', was: null, tape: null, word: null, label: '' };
  const now = last.value, at = scale.at(now);
  const gain = first === null ? null : words.moreIsBetter ? now - first : first - now;
  const word = gain === null ? at >= scale.aim[0] && at <= scale.aim[1] ? { icon: 'check', text: 'In your aim' } : null
    : Math.abs(gain) < words.least ? { icon: 'minus', text: 'As usual' }
      : gain > 0 ? { icon: 'arrow-up', text: words.better } : { icon: 'arrow-down', text: words.worse, quiet: true };
  return {
    ...base, value: words.value(now), after: words.after, was: first === null ? null : words.was(first),
    tape: { zoneFrom: scale.aim[0], zoneTo: scale.aim[1], now: at, then: first === null ? null : scale.at(first) }, word,
    label: `${name}: ${first === null ? '' : `${words.was(first)} over your first 10 flights, `}${words.value(now)} over your last ${last.counted}.${untold(last) ? ` ${untold(last)}.` : ''}`,
  };
}

export function formLines(view: Insights): FormLine[] {
  const { form } = view.home, { rate } = view.you, { band } = view;
  const bare = (v: number) => String(Math.round(v));
  const stable = form.approach.last10;
  const ofTen: Figure = { ...stable, value: stable.value === null || !stable.counted ? null : (stable.value / stable.counted) * 10 };
  const landing = formLine('touchdown', 'landing', 'Touchdown', rate.last10, rate.first10,
    { at: (v) => clamp((v / STRIP_TOP) * 100), aim: [(band.from / STRIP_TOP) * 100, (band.to / STRIP_TOP) * 100] },
    { before: 'Landing', after: '', value: (v) => `${numberText(v)} ft/min`, was: numberText, better: '', worse: '', least: Infinity });
  // Softer is not better: the band, not the direction.
  if (rate.last10.value !== null) {
    const now = Math.round(rate.last10.value);
    landing.word = now >= band.from && now <= band.to ? { icon: 'check', text: 'In your band' } : { icon: 'minus', text: 'Outside your band', quiet: true };
  }
  return [
    formLine('approach', 'stage-approach', 'Approach', ofTen, form.approach.first10, { at: (v) => clamp(v * 10), aim: [80, 100] },
      { before: 'Stable by 1,000 ft', after: '', value: () => `${stable.value} of ${stable.counted}`, was: bare, better: 'Steadier', worse: 'Less steady lately', least: 1, moreIsBetter: true }),
    landing,
    formLine('descent', 'stage-descent', 'Descent', form.descent.last10, form.descent.first10, less(8, 2),
      { before: 'Descent', after: 'off plan', value: blockText, was: bare, better: 'Closer', worse: 'Further off lately', least: 1 }),
    formLine('air', 'clock', 'Air time', form.airTime.last10, form.airTime.first10, less(12, 3),
      { before: 'Air time', after: 'off plan', value: blockText, was: bare, better: 'Closer', worse: 'Further off lately', least: 1.5 }),
    formLine('evening', 'timer', 'Evening', form.pushback.last10, form.pushback.first10, less(80, 45),
      { before: 'Pushback after', after: '', value: blockText, was: bare, better: 'Quicker', worse: 'Slower lately', least: 3 }),
  ];
}

// ---- The strip, the rhythm, the passport

export const STRIP = 20, STRIP_PHONE = 10, STRIP_TOP = 500;
/** The last 20 flights, oldest first, with empty places before the first. */
export function strip(rows: LogRow[]): (LogRow | null)[] {
  const last = rows.slice(0, STRIP).reverse();
  return [...Array<null>(STRIP - last.length).fill(null), ...last];
}

const day = (date: string) => Date.parse(`${date}T00:00:00Z`) / 86_400_000;

/** Flights in each of the last 10 times 7 days, oldest first; the last is the week the core counts. */
export function weeks(view: Insights): number[] {
  const counts = Array<number>(10).fill(0);
  for (const d of view.you.calendar.days) {
    const back = Math.floor((day(view.today) - day(d.date)) / 7);
    if (back >= 0 && back < 10) counts[9 - back] += d.flights;
  }
  return counts;
}

export function rhythm(view: Insights): string {
  const week = view.logbook.filter((r) => day(view.today) - day(r.date) < 7 && r.date <= view.today);
  const told = week.flatMap((r) => (r.blockMinutes === null ? [] : [r.blockMinutes]));
  const missing = untold({ counted: told.length, of: week.length });
  const block = told.length ? `, ${blockText(told.reduce((a, b) => a + b, 0))}${missing && ` (${missing})`}` : '';
  const last = [...view.types].sort((a, b) => b.lastFlown.localeCompare(a.lastFlown))[0];
  const ago = last ? day(view.today) - day(last.lastFlown) : 0;
  const flown = last?.name ? ` ${last.name} flown ${ago <= 0 ? 'today' : `${plural(ago, 'day')} ago`}.` : '';
  return `${week.length ? plural(week.length, 'flight') : 'No flights'} this week${block}.${flown}`;
}

/** The newest three, then home. */
export function stamps(view: Insights): { code: string; text: string; home: boolean }[] {
  const { airports, home } = view.airports;
  const been = airports.filter((a) => a.visits > 0);
  const away = been.filter((a) => a.code !== home).sort((a, b) => (b.firstVisit ?? '').localeCompare(a.firstVisit ?? ''));
  const own = been.find((a) => a.code === home);
  return [...away.slice(0, own ? 3 : 4).map((a) => ({ code: a.code, text: plural(a.visits, 'landing'), home: false })),
    ...(own ? [{ code: own.code, text: `Home, ${formatNumber(own.visits)}`, home: true }] : [])];
}
