// Invented values for the scenes and the tests of UsualStrip, TwoCounts, PlanSpread, WayLines, RunwayView and PointField, and of the drawings to pick from. Data only.
import type { BarsProps } from '../data/Bars.tsx';
import type { Gate, GateDotsProps } from '../data/GateDots.tsx';
import type { GroupRow } from '../data/GroupRows.tsx';
import type { PlanSpreadProps, SpreadRow } from '../data/PlanSpread.tsx';
import type { FieldPoint, PointFieldProps } from '../data/PointField.tsx';
import type { WayLinesProps, WayPoint } from '../data/WayLines.tsx';
import type { RunwayLanding, RunwayViewProps } from '../data/RunwayView.tsx';
import type { RoseLanding, WindRoseProps } from '../weather/WindRose.tsx';
import type { TwoCountsProps } from '../data/TwoCounts.tsx';
import type { UsualRow, UsualStripProps } from '../data/UsualStrip.tsx';

/** 1500 is "1,500". */
const long = (feet: number) => String(feet).replace(/\B(?=\d{3}$)/, ',');
/** `n` values that jump about between two ends, the same in each run. */
const jumping = (n: number, from: number, to: number, step = 1) => Array.from({ length: n }, (_, i) => from + Math.round((((i * 7 + 3) % n) / Math.max(1, n - 1)) * ((to - from) / step)) * step);
type Told = [id: string, name: string, figure: string, value: number, from: number, to: number, usual: [number, number], step?: number];
const TOLD: Told[] = [
  ['descent', 'Start of descent', '6 min late', 6, -6, 7, [-4, 5]], ['speed', 'Speed at 1,000 ft', '+22 kt', 22, 4, 25, [5, 21]], ['g', 'Touchdown', '1.24 G', 1.24, 1.12, 1.6, [1.17, 1.44], 0.01],
  ['past', 'Past the threshold', 'about 2,100 ft', 2100, 1000, 2400, [1100, 2150], 100], ['side', 'Off the centreline', 'about 10 ft', 10, 0, 40, [10, 30], 10], ['air', 'Air time without wind', '+1 min', 1, -5, 7, [-3, 5]], ['ground', 'Dispatch to off blocks', '64 min', 64, 28, 55, [31, 51]],
];
const SAY: Record<string, (v: number) => string> = {
  descent: (v) => `${Math.abs(v)} min ${v < 0 ? 'early' : 'late'}`, speed: (v) => `${v < 0 ? '-' : '+'}${Math.abs(v)} kt`, g: (v) => `${v.toFixed(2)} G`, past: (v) => `about ${long(v)} ft`, side: (v) => `about ${v} ft`, air: (v) => `${v < 0 ? '-' : '+'}${Math.abs(v)} min`, ground: (v) => `${v} min`,
};
/** The seven values of a flight after `n` others. From ten on they have their usual. */
export const usualRows = (n: number): UsualRow[] => TOLD.map(([id, name, figure, value, from, to, [low, high], step]) => ({
  id, name, figure, value, before: jumping(n, from, to, step), usual: n < 10 ? null : { from: low, to: high }, outside: n >= 10 && (value < low || value > high), said: n < 10 ? `${n} flights before this one.` : `Usual is ${low} to ${high}.`, say: SAY[id],
}));
export const STRIP: Omit<UsualStripProps, 'rows'> = { signs: { usual: 'your usual', flight: 'this flight', beyond: 'Beyond the strip:', earlier: ['an earlier flight', 'earlier flights'] } };
/** The last three rows: one flight before this one lay far beyond the others, this one does, and both do. */
export const farRows: UsualRow[] = usualRows(20).slice(4).map((r, i) => { const top = Math.max(...r.before) * 10; return { ...r, before: i === 1 ? r.before : [top, ...r.before.slice(1)], ...(i > 0 && { value: top / 2, figure: SAY[r.id](top / 2), outside: true }) }; });
/** A narrow usual with this flight on it, and just outside of it at either side, in the middle of the strip and at its ends. */
export const narrowRows: UsualRow[] = ([['on it', 50, 50], ['a little more', 51, 50], ['a little less', 49, 50], ['at the lower end', 1, 0], ['at the upper end', 99, 100]] as const).map(([name, value, at]) => ({
  id: name, name, figure: `${value} min`, value, before: [0, 25, 50, 75, 100, ...Array<number>(15).fill(at)], usual: { from: at, to: at }, outside: value !== at, said: `Usual is ${at}.`, say: (v) => `${v} min`,
}));
export const FEW_NOTE = 'Your usual shows after 10 flights on this type. 3 so far.';

export const COUNTS: TwoCountsProps = { groups: [{ id: 'late', name: 'Started down more than 2 min late', count: 31, of: 63 }, { id: 'rest', name: 'All others', count: 99, of: 116 }], word: 'of', counted: 'Stable at 1,000 ft' };

const ticks = (n: number, from: number, to: number, middle: number | null) => ({ each: jumping(n, from, to, 0.01).map((v) => +v.toFixed(2)), middle, said: `From ${from.toFixed(2)} G to ${to.toFixed(2)} G.` });
/** One scale for all rows; the last ones have no middle, and why. */
export const GROUPS: Record<'ticks' | 'shares', GroupRow[]> = {
  ticks: [
    { id: '0', name: 'Under 5 kt across', count: '29 flights', figure: '1.21 G', values: ticks(29, 1.08, 1.41, 1.21) }, { id: '1', name: '5 to 9 kt across', count: '14 flights, 12 with a value', figure: '1.27 G', values: ticks(12, 1.12, 1.62, 1.27) },
    { id: '2', name: '10 kt across and more', count: '7 flights', figure: 'too few to say', quiet: true, values: ticks(7, 1.15, 1.48, null) }, { id: '3', name: 'To XEXD', count: '9 flights', figure: 'not worked out yet', quiet: true }, { id: '4', name: 'To XEXE', count: 'no flight', figure: '', quiet: true },
  ],
  shares: [
    { id: 'a', name: 'To XEXA', count: '73 flights', figure: '49 of 73 stable', share: { count: 49, of: 73 } }, { id: 'd', name: 'All other airports, with a name that needs more than the one line it has on a phone', count: '28 flights', figure: '17 of 28 stable', share: { count: 17, of: 28 } },
    { id: 'n', name: 'To XEXE', count: '8 flights', figure: '0 of 8 stable', share: { count: 0, of: 8 } }, { id: 'f', name: 'To XEXF', count: '6 flights', figure: 'too few to say', quiet: true },
  ],
};

const minutes = (at: number | null) => (at === null ? null : { at, text: at ? `${Math.abs(at)} min ${at > 0 ? 'more' : 'less'}` : 'as planned' });
const middle = (all: readonly (number | null)[]) => { const v = all.filter((n): n is number => n !== null).sort((a, b) => a - b), half = v.length / 2; return v.length ? (v[Math.floor(half)] + v[Math.ceil(half) - 1]) / 2 : null; };
export const spread = (name: string, all: readonly (number | null)[]): SpreadRow => ({ id: name, name, flights: all.map(minutes), middle: minutes(middle(all)) });
/** The five measures of the last `n` flights. */
export const spreads = (n: number): SpreadRow[] => ([['Air time', -16, 13, -4], ['Taxi out', -3, 9, 2], ['Taxi in', -3, 6, 1], ['Dispatch to off blocks', -6, 11, 15], ['On stand', -10, 31, 14]] as const).map(([name, from, to, last]) => spread(name, [...jumping(n - 1, from, to), last]));
export const PLAN: Omit<PlanSpreadProps, 'rows'> = {
  label: 'Minutes against the plan, a point for each flight.', words: { plan: 'plan', unit: 'min' }, head: ['Measure', 'Last flight', 'Middle', 'Every flight'], none: "can't tell",
  signs: { last: 'last flight', each: 'each flight', middle: 'the middle' }, empty: 'No flight had a plan.',
};

export const WAY: Omit<WayLinesProps, 'points'> = {
  label: 'The wind along the way, told and met.', words: { over: 'behind', under: 'ahead', unit: 'kt', from: 'XEXB', to: '541 NM' }, head: ['Point', 'Told', 'Met'],
  signs: { told: 'told in the plan', met: 'met' }, empty: "The wind along the way can't be drawn.",
};
const MILES = [6, 41, 96, 188, 290, 377, 452, 508, 541], blows = (kt: number | null) => (kt === null ? "can't tell" : `${Math.abs(kt)} kt ${kt > 0 ? 'behind' : 'ahead'}`);
export const way = (told: (number | null)[], met: (number | null)[]): WayPoint[] => MILES.map((nm, i) => ({ name: `XAAA${'ABCDEFGHI'[i]}`, nm, told: told[i], met: met[i], toldText: blows(told[i]), metText: blows(met[i]) }));

const aside = (feet: number) => (feet ? `${Math.abs(feet)} ft ${feet > 0 ? 'right' : 'left'}` : 'on the centreline');
export const landing = (i: number, past: number | null, side: number | null, g: number | null): RunwayLanding => ({
  id: `f${i}`, name: `${i + 1} Dec, XEXB to XEXA`, past, side, touch: g === null ? null : g > 1.5 ? 'firm' : 'soft', figure: g === null ? "can't tell" : `${g.toFixed(2)} G`,
  place: past === null ? "can't tell" : side === null ? `about ${long(past)} ft past the threshold` : past < 0 ? `about ${long(-past)} ft before the threshold, ${aside(side)}` : `about ${long(past)} ft past the threshold, ${aside(side)}`,
});
const PLACES: [past: number, side: number, g: number][] = [
  [1200, -10, 1.21], [1300, 0, 1.18], [1300, 10, 1.55], [1300, 20, 1.3], [1400, -10, 1.24], [1400, 20, 1.2], [1500, 20, 1.33], [1600, -30, 1.41], [1600, -10, 1.27], [1600, 0, 1.19], [1700, 0, 1.72], [1800, -10, 1.36], [1800, 10, 1.22], [1800, 20, 1.25], [2100, 10, 1.31], [2200, -10, 1.29], [2300, 10, 1.62], [2100, 0, 1.24],
];
export const LANDINGS = PLACES.map(([past, side, g], i) => landing(i, past, side, g));
export const RUNWAY: Omit<RunwayViewProps, 'landings'> = {
  label: 'The runway from above with your touchdowns.', words: { threshold: 'threshold', short: '0', unit: 'ft', larger: ['Landing from the left. Sideways is drawn', 'times larger.'], beyond: 'Beyond the drawing:', more: ['and', 'more'], together: { of: 'One of', place: 'landings on this place.', spot: 'landings drawn on this spot.', next: 'Press it for the next one.', enter: 'Enter opens this one.' } }, head: ['Flight', 'Place', 'Touchdown'],
  signs: { newest: 'newest', soft: 'soft or good', firm: 'firm or hard', none: 'touchdown not recorded', along: 'centreline not known' }, empty: 'No landing has a place on its runway.',
};
/** The wind at a landing, in knots: ahead or behind, and from the left or the right. */
export const windOn = (along: number, across: number): string => [along && `${Math.abs(along)} kt ${along < 0 ? 'ahead' : 'behind'}`, across && `${Math.abs(across)} kt from the ${across > 0 ? 'left' : 'right'}`].filter(Boolean).join(', ') || 'none along or across';
export const inWind = (one: RunwayLanding, along: number, across: number): RunwayLanding => ({ ...one, air: { wind: { along, across }, text: `the wind at touchdown: ${windOn(along, across)}` } });
export const rose = (i: number, along: number, across: number, near: RoseLanding['near'] = true): RoseLanding => ({ id: `f${i}`, name: `${(i % 28) + 1} Dec, XEXB to XEXA, runway 24`, wind: { along, across }, text: windOn(along, across), near, more: `${near === null ? 'Centreline not known' : near ? 'About 10 ft off the centreline' : 'About 40 ft off the centreline'}, 1.24 G.` });
/** Sixty of them, most from ahead, the newest 8 kt ahead and 9 kt from the right. */
export const ROSE = Array.from({ length: 60 }, (_, i) => { const across = ((i * 13) % 31) - 15; return i === 59 ? rose(i, -8, -9) : rose(i, 3 - ((i * 7) % 15), across, i % 17 === 5 ? null : Math.abs(across) <= 10); });
export const WINDS_AT: Omit<WindRoseProps, 'landings' | 'pick'> = {
  label: 'The wind at your last landings, seen in the landing direction', words: { lead: 'You land upwards in this picture. Each point is one landing. Its wind blew from there towards you; the farther out, the stronger.', unit: 'kt', beyond: RUNWAY.words.beyond, more: RUNWAY.words.more, together: { ...RUNWAY.words.together, place: 'landings with this wind.' } },
  head: ['Flight', 'Wind', 'Place and touchdown'], signs: { newest: 'newest', in: 'within 20 ft of the centreline', out: 'farther off', none: 'centreline not known' },
};
/** 300 of them, many on one place. */
export const MANY = Array.from({ length: 300 }, (_, i): RunwayLanding => ({ ...landing(i, 900 + ((i * 37) % 23) * 70, ((i * 11) % 9) * 10 - 40, 1.1 + ((i * 7) % 12) / 20), name: `${(i % 28) + 1} Dec, XEXB to XEXA` }));

/** Wind across against feet off the centreline. */
export const field = (i: number, along: number, up: number | null, g = 1.24): FieldPoint => ({ id: `f${i}`, name: `${(i % 28) + 1} Dec, XEXB to XEXA`, along, up, place: `${along} kt across, ${up === null ? 'centreline not known' : up ? `about ${up} ft off` : 'under 5 ft off'}`, figure: `${g.toFixed(2)} G` });
const WINDS: [along: number, up: number][] = [[2, 0], [3, 10], [12, 30], [5, 10], [0, 0], [8, 20], [15, 40], [4, 0], [11, 20], [7, 10], [13, 30], [1, 10], [6, 0], [10, 20], [3, 0], [18, 40], [9, 10], [2, 20], [14, 20], [9, 10]];
export const FIELDS = WINDS.map(([along, up], i) => field(i, along, up));
export const FIELD: Omit<PointFieldProps, 'points'> = {
  label: 'Wind across and feet off the centreline at your last landings', along: { unit: 'kt', step: 10, to: 20, most: 40 }, up: { unit: 'ft', step: 20, to: 40, most: 100 },
  words: { beyond: RUNWAY.words.beyond, more: RUNWAY.words.more, together: RUNWAY.words.together }, head: ['Flight', 'Wind and place', 'Touchdown'], signs: { newest: 'newest', each: 'a landing', none: 'centreline not known' }, empty: 'No landing has a wind across.',
};

const GATE_DAYS = Array.from({ length: 20 }, (_, i) => ({ id: `f${i}`, name: `${i + 1} Dec, XEXB to XEXA` }));
const gates = (not: number[], none: number[]): Gate[] => GATE_DAYS.map((_, i) => (not.includes(i) ? 'not' : none.includes(i) ? 'none' : 'yes'));
export const GATES: Omit<GateDotsProps, 'pick'> = {
  label: ([high]) => `Stable at 1,000 ft on ${high.stable} of ${high.of}`, flights: GATE_DAYS, rows: [{ id: 'high', name: '1,000 ft', short: '1,000', values: gates([2, 7, 14], [11]) }, { id: 'low', name: '500 ft', short: '500', values: gates([14], [11]) }],
  head: 'Flight', words: { yes: 'stable', not: 'not yet', none: 'not recorded' }, newest: 'newest', empty: 'Your first approach shows here.',
};
export const HOURS: Extract<BarsProps, { columns: unknown }> = {
  label: 'Flights by local hour of the start', head: ['Hour', 'Flights'], bar: 'an hour',
  columns: [0, 0, 1, 1, 2, 3, 6, 9, 8, 4, 2].map((n, i) => ({ id: `h${i}`, name: `${12 + i} to ${13 + i} o'clock`, foot: `${12 + i}`, over: n ? `${n}` : undefined, value: n, figure: n === 1 ? '1 flight' : `${n || 'no'} flights` })),
};
