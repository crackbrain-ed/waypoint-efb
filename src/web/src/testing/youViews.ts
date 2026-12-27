// What the tab You is drawn from in its tests, its scene and the check of the maps: invented flights, and what each view leaves out. The
// medians are worked out as the core does it.
import type { Insights, LogRow, Most } from '../state.ts';
import { loadInsights } from './snapshots.ts';

const none = { value: null, counted: 0, of: 0 };
const middle = (values: number[]) => { const v = [...values].sort((a, b) => a - b); return v.length ? (v[(v.length - 1) >> 1] + v[v.length >> 1]) / 2 : null; };
const wave = (i: number, x: number) => Math.sin(i * 2.4 + x * 0.9) * 0.5 + Math.sin(i * 5.1 + x * 0.37) * 0.5;
const wordOf = (g: number): LogRow['word'] => (g < 1.2 ? 'soft' : g <= 1.5 ? 'good' : g < 1.75 ? 'firm' : 'hard');
const last = (values: (number | null)[], n: number) => { const some = values.slice(0, n), told = some.filter((v) => v !== null); return { value: middle(told), counted: told.length, of: some.length }; };

/** Every figure that comes from the landings, anew from the logbook. */
export function landed(view: Insights): Insights {
  const rows = view.logbook, rates = rows.map((r) => r.rate), gs = rows.map((r) => r.g), told = [...rows].reverse().filter((r) => r.rate !== null), first = (v: (number | null)[]) => (rows.length < 20 ? null : middle([...v].reverse().filter((x) => x !== null).slice(0, 10)));
  const range = rates.filter((r) => r !== null).slice(0, 20).sort((a, b) => a - b);
  view.you.rate = { last10: last(rates, 10), first10: first(rates), rangeFrom: range.length < 20 ? null : middle(range.slice(0, 10)), rangeTo: range.length < 20 ? null : middle(range.slice(10)) };
  view.home.form.touchdown = { ...view.home.form.touchdown, last10: last(gs, 10), first10: first(gs) };
  view.you.trend = {
    of: rows.length,
    points: told.map((r, i) => ({ id: r.id, date: r.date, rate: r.rate!, inBand: r.rate! >= view.band.from && r.rate! <= view.band.to, median: i < 4 ? null : middle(told.slice(Math.max(0, i - 9), i + 1).map((t) => t.rate!)), latest: r.id === rows[0].id, best: told.length > 3 && i === told.length - 7, g: r.g, word: r.word })),
  };
  return view;
}

/** The wind across, which the example book has none of, and an airport with a name that was flown to before. */
function storied(view: Insights): Insights {
  const winds: Most['flight'][] = [];
  for (const m of [...view.chapters.months].reverse()) {
    const rows = view.logbook.filter((r) => r.date.startsWith(`${m.year}-${String(m.month).padStart(2, '0')}`) && r.to), row = rows[m.month! % rows.length];
    m.across = { ...m.across, flight: { id: row.id, date: row.date, from: row.from, to: row.to, value: 6 + (m.month! * 5) % 14, g: row.g }, counted: m.flights };
    winds.push(m.across.flight);
  }
  const most = (all: Most['flight'][], of: number): Most => ({ flight: all.reduce((a, b) => (b!.value > a!.value ? b : a)), counted: of, of, asMuch: 0, waits: false });
  const november = view.chapters.months.find((m) => m.month === 11)!, last = view.logbook.find((r) => r.date.startsWith('2025-11'))!;
  november.firstLandings = [{ id: last.id, date: last.date, code: 'XEXB', withWayPoint: true, earlierUnknown: false }];
  for (const { year } of view.chapters.years) year.across = most(winds.filter((w) => w!.date.startsWith(`${year.year}`)), year.flights);
  // A landing without a G ends a run, and there is one among the newest.
  const runs = view.logbook.map((r) => (r.word === 'soft' || r.word === 'good' ? 'x' : ' ')).join('').split(' ').map((r) => r.length), longest = Math.max(...runs);
  view.marks = view.marks && { ...view.marks, across: most(winds, view.flights), run: longest >= 2 ? longest : null };
  view.you.milestones = view.you.milestones.filter((m) => m.kind !== 'bandStreak' || runs[0] >= 5);
  return view;
}
/** The same book in the October of its first year: two months are still to come, and one went by without a flight. */
function inOctober(): Insights {
  const view = flown('full-imported'), { years: [, told] } = view.chapters, { year } = told;
  const airMinutes = told.airMinutes.map((m, i) => (i > 9 || i === 7 ? { value: null, counted: 0, of: 0 } : m)), flights = airMinutes.reduce((n, m) => n + m.of, 0);
  view.today = '2025-10-28';
  const part = <T extends object>(all: T): T => ({ ...all, counted: flights, of: flights }), wind = view.logbook.filter((r) => r.date <= '2025-10-25').at(-1)!;
  view.chapters = {
    ...view.chapters, months: view.chapters.months.filter((m) => m.year === 2025 && m.month! < 11 && m.month !== 8),
    years: [{ ...told, airMinutes, touchdowns: told.touchdowns.slice(0, 2).map((t, i) => ({ ...t, g: { ...t.g, counted: 9, of: 9 }, rate: { ...t.rate, counted: 9 - i, of: 9 } })), year: {
      ...year, flights, through: '2025-10-25', route: { ...year.route!, flights: 7 }, stable: { ...year.stable, stable: 12, judged: flights, of: flights }, pushbackMinutes: part({ ...year.pushbackMinutes, value: 655 }),
      across: part({ ...year.across, flight: { ...year.across.flight!, id: wind.id, date: wind.date, to: wind.to, value: 14 } }), longest: part(year.longest), airMinutes: { value: airMinutes.reduce((n, m) => n + (m.value ?? 0), 0), counted: flights, of: flights },
    } }],
  };
  return view;
}

/** Forty flights with landings of every kind; the second one without a G, the twelfth without anything. */
function flown(name: 'full' | 'full-imported', change: (view: Insights) => void = () => {}): Insights {
  const view = loadInsights(name);
  view.logbook = view.logbook.map((row, i) => {
    const n = view.logbook.length - i, g = i === 1 || i === 11 ? null : +(1.33 + wave(n, 3) * 0.2 + n * -0.002).toFixed(2);
    return { ...row, g, word: g === null ? null : wordOf(g), gReason: g === null ? 'notRecorded' : null, rate: i === 11 ? null : Math.round(((g ?? 1.3) - 1) * 560 + 45 + 20 * wave(n, 9)) };
  });
  view.home.scores = view.home.scores.map((s, i) => ({ ...s, landing: i === 8 ? null : Math.round(80 + 14 * wave(i, 5)), flight: i === 8 || i === 3 ? null : Math.round(84 + 9 * wave(i, 2)) }));
  view.home.scores = view.home.scores.map((s, i, all) => { const told = all.slice(0, i + 1).flatMap((p) => (p.landing === null ? [] : [p.landing])); return { ...s, median: s.landing === null || told.length < 5 ? null : middle(told.slice(-5)) }; });
  change(view);
  return storied(landed(view));
}
const goal = (from: number, to: number): Insights['coaching']['goals'][number] => ({ id: 'rate', from, to, last: [], met: 0, unjudged: 0, try: null });
const muted: Insights['coaching']['muted'] = [{ topic: 'slowEarlier', until: '2026-02-01' }, { topic: 'descentLate', until: null }];

export const youViews = {
  full: () => flown('full-imported', (view) => { view.coaching = { ...view.coaching, goals: [goal(120, 200)], muted }; }),
  // Fifteen years have a page.
  'no import': () => {
    const view = flown('full', (v) => { v.logbook[0] = { ...v.logbook[0], g: 1.82, word: 'hard', rate: 610 }; }), { years } = view.chapters, { year, ...told } = years[1];
    for (let i = 1; i < 15; i++) years.push({ ...told, year: { ...year, year: year.year - i } });
    return view;
  },
  // Recorded before wayPoint kept the G.
  'without G': () => flown('full', (view) => { view.coaching = { ...view.coaching, goals: [goal(100, 300)] }; view.logbook = view.logbook.map((r) => ({ ...r, g: null, word: null, gReason: 'notRecorded' })); }),
  few: () => loadInsights('four'),
  first: () => loadInsights('one'),
  // One flight, and nothing of it was recorded but that it was.
  'not recorded': () => {
    const view = loadInsights('one');
    view.logbook = view.logbook.map((r) => ({ ...r, g: null, word: null, gReason: 'notRecorded', rate: null, blockMinutes: null }));
    view.home.scores = view.home.scores.map((s) => ({ ...s, landing: null, flight: null, median: null }));
    view.you = { ...view.you, blockMinutes: { ...none, of: 1 }, latelyMinutes: 0, stable: { stable: 0, judged: 0, cantTell: 1 }, hours: { ...view.you.hours, cells: [], noStart: 1 } };
    return landed(view);
  },
  imported: () => loadInsights('imported'),
  none: () => loadInsights('none'),
} satisfies Record<string, () => Insights>;
/** The page of a year, one press from You. */
export const yearViews = {
  year: () => youViews.full(),
  'year now': inOctober,
} satisfies Record<string, () => Insights>;
