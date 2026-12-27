// An invented recorded flight for the scenes and the tests of the charts. Data only.
import { atGate, type ApproachPoint, type ApproachWords, type FlownApproach } from '../lib/approach.ts';
import { daysOf, type DayAt } from '../lib/days.ts';
import type { ApproachLanesProps, LaneApproach } from '../data/ApproachLanes.tsx';
import type { DayGridProps, FlownDay } from '../data/DayGrid.tsx';
import type { EveningPiece } from '../data/EveningLine.tsx';
import type { FigureTableProps } from '../data/FigureTable.tsx';
import type { StripType } from '../data/TypeStrips.tsx';
import type { HeightAt, ProfileChartProps } from '../data/ProfileChart.tsx';
import type { Gate } from '../data/GateDots.tsx';
import type { Told, TrendKey, TrendPoint } from '../data/TrendLine.tsx';

/** 12,500: written out here, as the scenes have no page around them. */
const grouped = (n: number) => `${n}`.replace(/\B(?=(\d{3})+$)/g, ',');

// ---- The last landings

const G: (number | null)[] = [1.28, 1.34, 1.22, 1.56, 1.21, 1.17, 1.38, 1.19, 1.27, 1.31, 1.3, null, 1.24, 1.33, 1.57, 1.23, 1.22, 1.42, 1.29, 1.24];
const DAYS = ['18 Oct', '20 Oct', '25 Oct', '1 Nov', '2 Nov', '8 Nov', '9 Nov', '15 Nov', '21 Nov', '23 Nov', '29 Nov', '6 Dec', '7 Dec', '13 Dec', '14 Dec', '19 Dec', '20 Dec', '27 Dec', '2 Jan', '10 Jan'];
const wordOf = (g: number) => (g < 1.2 ? 'soft' : g <= 1.5 ? 'good' : 'firm');
export const landings: TrendPoint[] = G.map((g, i) => ({
  id: `f${i}`, value: g, inBand: g !== null && g <= 1.5, name: DAYS[i], figure: g === null ? 'Not recorded' : `${g.toFixed(2)} G`,
  said: g === null ? `${DAYS[i]}: the landing was not recorded.` : `${DAYS[i]}: ${g.toFixed(2)} G, ${wordOf(g)}, ${Math.round(g * 120)} ft/min.`,
}));
export const LANDINGS = { label: (shown: number) => `G at touchdown of your last ${shown} landings`, band: { from: 1.2, to: 1.5, text: 'good, 1.2 to 1.5 G' }, scale: { from: 1.05, to: 1.65 }, head: ['Day', 'G at touchdown'] as const, press: 'example', signs: { in: 'soft or good', out: 'firm or hard', none: 'not recorded', newest: 'the newest' } as TrendKey };

const middle = (values: number[]) => { const v = [...values].sort((a, b) => a - b), m = v.length >> 1; return v.length % 2 ? v[m] : (v[m - 1] + v[m]) / 2; };
/** The usual value of the last few up to each, once there are five. */
const usually = (values: (number | null)[], of: number, say: (v: number) => string): (Told | null)[] => values.map((_, i) => { const told = values.slice(0, i + 1).filter((v) => v !== null); return told.length < 5 ? null : { value: middle(told.slice(-of)), figure: say(middle(told.slice(-of))) }; });

const RATES = [180, 220, 150, 310, 140, 130, 240, 120, 170, 200, 190, null, 160, 210, 290, 150, 140, 260, 185, 150], SCORES = [78, 74, 70, 62, 88, 90, 72, 69, 86, 84, 80, null, 88, 77, 58, 87, 90, 73, 85, 92];
export const GATES = (i: number): Gate[] => (i === 11 ? ['none', 'none'] : [[2, 7, 14].includes(i) ? 'not' : 'yes', i === 14 ? 'not' : 'yes']);
const stable = (i: number) => (i === 11 ? 'gates not recorded' : GATES(i)[0] === 'yes' ? 'stable by 1,000 ft' : GATES(i)[1] === 'yes' ? 'stable by 500 ft' : 'not yet stable at 500 ft');
/** The last 20 of the home page. `noG`: these were recorded without G, so their rate stands for them: in the band up to 250 ft/min. */
export const last20 = (noG: readonly number[] = []): TrendPoint[] => landings.map((p, i) => {
  const rate = RATES[i], extra = { also: rate === null ? null : `${rate} ft/min`, gates: GATES(i), score: SCORES[i] === null ? null : `${SCORES[i]}` };
  if (rate === null) return { ...p, ...extra };
  const said = `${rate} ft/min, ${stable(i)}, score ${SCORES[i]}`, inBand = rate >= 100 && rate <= 250;
  return noG.includes(i) ? { ...p, ...extra, value: null, other: true, inBand, figure: `${rate} ft/min`, said: `${p.name}: ${rate} ft/min, ${inBand ? 'in' : 'outside'} your band, G not recorded, ${stable(i)}, score ${SCORES[i]}` } : { ...p, ...extra, said: `${p.name}: ${p.figure}, ${wordOf(p.value!)}, ${said}` };
});
export const LAST20 = {
  ...LANDINGS, label: (shown: number) => `G at touchdown, stable at 1,000 and 500 ft, and score of your last ${shown} flights`, band: { from: 1.2, to: 1.5 }, scale: { from: 1.05, to: 1.7 }, side: [{ at: 1.35, text: 'good' }, { at: 1.1, text: 'soft' }, { at: 1.6, text: 'firm' }, { at: 2.2, text: 'hard' }],
  other: { name: 'ft/min' }, also: { name: 'Landing rate', none: 'Not recorded' }, gates: [{ id: '1000', name: '1,000 ft', short: '1,000' }, { id: '500', name: '500 ft', short: '500' }], score: { name: 'score' }, gateWords: { yes: 'stable', not: 'not yet', none: 'not recorded' }, none: 'No score',
  signs: { in: 'soft or good, stable', out: 'firm or hard, not yet stable', none: 'not recorded', newest: 'the last flight' } as TrendKey,
};

const MONTHS = ['Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec', 'Jan'], wave = (i: number, x: number) => Math.sin(i * 2.4 + x * 0.9) * 0.5 + Math.sin(i * 5.1 + x * 0.37) * 0.5;
const monthOf = (i: number) => Math.floor((i * MONTHS.length) / 48);
/** 48 landings since March: every one, in G or in ft/min. */
const every = (values: (number | null)[], good: (v: number) => boolean, say: (v: number) => string, more: (i: number) => Partial<TrendPoint> = () => ({})): TrendPoint[] => {
  const usual = usually(values, 10, say);
  return values.map((value, i) => ({
    id: `e${i}`, value, inBand: value !== null && good(value), name: `${(i * 7) % 28 + 1} ${MONTHS[monthOf(i)]}`, figure: value === null ? 'Not recorded' : say(value), said: `${(i * 7) % 28 + 1} ${MONTHS[monthOf(i)]}: ${value === null ? 'not recorded' : say(value)}.`,
    usual: usual[i], best: i === 41, ...((i === 0 || monthOf(i) !== monthOf(i - 1)) && { month: MONTHS[monthOf(i)] }), ...more(i),
  }));
};
const EVERY_G = Array.from({ length: 48 }, (_, i) => (i < 28 ? +(1.33 + wave(i, 3) * 0.2 + (28 - i) * 0.003).toFixed(2) : G[i - 28]));
const EVERY = { form: 'dots', usual: 'Usual, last 10', none: 'Not yet', bestWord: 'best landing score', press: 'example' } as const;
export const everyG = {
  ...EVERY, label: (n: number) => `G at touchdown of your ${n} landings since March`, points: every(EVERY_G.map((g, i) => ([5, 6, 20].includes(i) ? null : g)), (g) => g <= 1.5, (g) => `${g.toFixed(2)} G`, (i) => ([5, 6].includes(i) ? { other: true, inBand: i === 5, figure: `${i === 5 ? 180 : 320} ft/min` } : {})),
  band: { from: 1.2, to: 1.5 }, scale: { from: 1.05, to: 1.7 }, side: [{ at: 1.35, text: 'good' }, { at: 1.1, text: 'soft' }, { at: 1.6, text: 'firm' }], other: { name: 'ft/min' }, head: ['Day', 'G at touchdown'] as const,
  signs: { in: 'soft, good or in your band', out: 'firm, hard or not in it', none: 'not recorded', newest: 'the newest', usual: 'your usual, last 10', best: 'your best landing score' } as TrendKey,
};
export const everyRate = {
  ...EVERY, label: (n: number) => `Landing rate of your ${n} landings since March`, points: every(EVERY_G.map((g, i) => (g === null ? null : Math.round((g - 1) * 560 + 20 * wave(i, 9)))), (r) => r >= 100 && r <= 250, (r) => `${Math.round(r)} ft/min`),
  band: { from: 100, to: 250 }, goal: { from: 120, to: 200 }, scale: { from: 0, to: 400 }, side: [0, 200, 400].map((at) => ({ at, text: `${at}` })), lines: true, head: ['Day', 'Landing rate'] as const,
  signs: { in: 'in your band', out: 'not in it', none: 'not recorded', newest: 'the newest', band: 'your band', goal: 'your goal, 120 to 200 ft/min', usual: 'your usual, last 10', best: 'your best landing score' } as TrendKey,
};
const FLIGHT_SCORES = SCORES.map((s, i) => (s === null || i === 3 ? null : Math.round(84 + 9 * wave(i, 2)))), USUAL_SCORE = usually(SCORES, 5, (v) => `${v}`);
export const scores = {
  form: 'scores', label: (n: number) => `Landing score and flight score of your last ${n} flights`, scale: { from: 50, to: 100 }, side: [100, 80, 60].map((at) => ({ at, text: `${at}` })), lines: true, head: ['Day', 'Landing score'] as const, usual: 'Usual, last 5', second: 'Flight score', none: 'No score', press: 'example',
  points: landings.map((p, i): TrendPoint => ({ id: p.id, name: p.name, value: SCORES[i], inBand: true, figure: SCORES[i] === null ? 'No score' : `${SCORES[i]}`, said: SCORES[i] === null ? `${p.name}: no score.` : `${p.name}: landing score ${SCORES[i]}, flight score ${FLIGHT_SCORES[i] ?? 'not told'}.`, usual: USUAL_SCORE[i], second: FLIGHT_SCORES[i] === null ? null : { value: FLIGHT_SCORES[i]!, figure: `${FLIGHT_SCORES[i]}` } })),
  signs: { line: 'landing score', newest: 'the last flight', second: 'flight score', usual: 'usual landing score, last 5', none: 'no score' } as TrendKey,
} as const;

// ---- The whole flight, in minutes

const way = (...all: [number, number | null][]): HeightAt[] => all.map(([at, height]) => ({ at, height }));
const clock = (minute: number) => `${10 + Math.floor(minute / 60)}:${String(minute % 60).padStart(2, '0')}Z`;
export const flownAt = (at: number) => {
  const after = flown.findIndex((p) => p.at >= at), b = flown[Math.max(after, 1)], a = flown[Math.max(after, 1) - 1], share = (at - a.at) / (b.at - a.at);
  return a.height === null || b.height === null || (at > 38 && at < 46) ? null : Math.round(a.height + (b.height - a.height) * share);
};
export const flown = way([3, 0], [8, 0], [14, 9000], [22, 22000], [26, 25000], [38, 25000], [46, 25000], [58, 25000], [70, 10000], [80, 2500], [85, 0], [91, 0]);
export const flight = {
  label: 'The altitude you flew over the altitude planned: climb to 25,000 ft, descent from 10:58Z', scale: { from: 0, to: 91 }, flown,
  plan: way([5, 0], [10, 0], [18, 14000], [27, 25000], [56, 25000], [68, 9000], [82, 0], [87, 0]),
  gaps: [{ from: 38, to: 46, words: 'Not recorded 10:38Z to 10:46Z' }],
  marks: [
    { id: 'to', plan: 10, planHeight: 0, flown: 8, height: 0, text: 'Take-off 10:08Z', words: '2 min early', side: 'end' }, { id: 'ld', plan: 82, planHeight: 0, flown: 85, height: 0, text: 'Landing 11:25Z', words: '3 min late', side: 'end' },
    { id: 'toc', plan: 27, planHeight: 25000, flown: 26, height: 25000, text: 'Top of climb 10:26Z', words: '1 min early', side: 'start' }, { id: 'tod', plan: 56, planHeight: 25000, flown: 58, height: 25000, text: 'Top of descent 10:58Z', words: '2 min late', side: 'end' },
  ],
  stages: [{ id: 'out', icon: 'stage-taxi-out', name: 'Taxi out', at: 5.5 }, { id: 'climb', icon: 'stage-climb', name: 'Climb', at: 17 }, { id: 'cruise', icon: 'stage-cruise', name: 'Cruise', at: 42 }, { id: 'descent', icon: 'stage-descent', name: 'Descent', at: 71 }, { id: 'in', icon: 'stage-taxi-in', name: 'Taxi in', at: 88 }],
  levels: [{ height: 10000, name: 'FL100' }, { height: 20000, name: 'FL200' }], ticks: [30, 60].map((at) => ({ at, text: clock(at) })),
  from: 'XEXA', to: 'XEXB', lineWords: 'flown, with the plan dotted', empty: 'No track was recorded',
} satisfies ProfileChartProps;
export const read = (at: number | null) => (at === null ? null : { at, height: flownAt(at), name: clock(Math.round(at)), text: flownAt(at) === null ? 'Not recorded' : `${grouped(flownAt(at)!)} ft` });
/** Over the distance, in nautical miles, with the real flight. */
export const distance = {
  label: 'Altitude over distance: your flight, the plan and the real flight', scale: { from: 0, to: 196 }, flown: way([0, 0], [40, 18000], [66, 25000], [128, 25000], [170, 7000], [194, 0]),
  plan: way([0, 0], [60, 25000], [122, 25000], [190, 0]), real: way([0, 0], [30, 17000], [52, 27000], [134, 27000], [176, 6000], [196, 0]),
  from: 'XEXA', to: 'XEXB, 196 NM', lineWords: 'flown, the plan dotted, the real flight dashed',
} satisfies ProfileChartProps;

/** Under way: the plan, what has been flown, and what is expected now for the rest. */
export const underWay = {
  ...flight, flown: flown.filter((p) => p.at <= 38), gaps: [], lineWords: 'flown so far, the plan dotted',
  marks: [flight.marks[0], flight.marks[2], { id: 'tod', plan: 56, planHeight: 25000, estimate: 61, text: 'Top of descent 11:01Z', words: 'in 23 min', side: 'end' }, { id: 'ld', plan: 82, planHeight: 0, estimate: 87, text: 'Landing 11:27Z', words: 'estimate, 5 min late', side: 'end' }],
} satisfies ProfileChartProps;

// ---- The approach

const near = Array.from({ length: 41 }, (_, i): ApproachPoint => {
  const nm = 10 - i / 4, settled = nm < 4;
  return { distanceNm: nm, heightFt: Math.round(Math.min(3000, nm * 318)), speedKt: Math.round(settled ? 136 + nm : 140 + (nm - 4) * 9), sinkFpm: Math.round(nm > 9.5 ? 300 : 720 + 40 * Math.sin(nm * 2)), flaps: nm > 7 ? 0 : nm > 4.5 ? 2 : 3, gearDown: nm < 5.5 };
});
const gate = (feet: number, speed: boolean) => ({ feet, checks: [{ id: 'speed', ok: speed, reason: null }, { id: 'path', ok: true, reason: null }] });
export const approach: FlownApproach = {
  approach: { points: near, touchdownRateFpm: 150, reason: null }, gates: [gate(1000, false), gate(500, true)], limits: { speedChangeKt: 5 },
  metrics: { 'gate1000.speed': { value: 139 }, 'gate1000.speedChange': { value: -9 }, 'gate1000.sink': { value: 742 }, 'gate500.speed': { value: 138 }, 'gate500.speedChange': { value: -1 }, 'gate500.sink': { value: 712 } },
};
/** With a gap, no speed, no flaps, and no glide path to judge it by. */
export const poorApproach: FlownApproach = {
  ...approach, approach: { touchdownRateFpm: null, reason: null, flapsReason: 'never', points: near.map((p, i) => ({ ...p, speedKt: null, flaps: null, ...(i > 14 && i < 19 && { heightFt: null, sinkFpm: null, gearDown: null }) })) },
  gates: approach.gates.map((g) => ({ ...g, checks: g.checks.map((c) => ({ ...c, ok: null, reason: 'slope' })) })),
};
export const noApproach: FlownApproach = { approach: { points: [], touchdownRateFpm: null, reason: 'touchdown' }, gates: [], metrics: {} };
const REASONS: Record<string, string> = { never: "The value never changed all flight, so wayPoint can't trust it.", slope: 'No glide path signal was received.', touchdown: 'No touchdown was recorded.' };
const why = (reason: string | null) => REASONS[reason ?? ''] ?? 'This flight has no reading of it.';
export const APPROACH_WORDS: ApproachWords = {
  label: 'The approach from 10 nautical miles to the touchdown in four lanes: path, speed, sink rate and configuration, with the gates.', lanes: { path: 'Path', speed: 'Speed', sink: 'Sink rate', configuration: 'Configuration' },
  number: (n) => grouped(Math.abs(Math.round(n))), ft: (n) => `${n} ft`, kt: (n) => `${n} kt`, fpm: (n) => `${n} ft/min`, nm: (n) => `${n} NM`, touchdown: 'Touchdown', atTouchdown: 'at touchdown',
  flaps: (position) => `Flaps position ${position}`, trend: { steady: 'steady', notSteady: 'not steady', slowing: 'still slowing', speeding: 'speeding up' },
  path: (_, g) => (g.checks.find((c) => c.id === 'path')!.ok === null ? null : 'On the glide path'), noPath: (reason) => `Against the path: not judged. ${why(reason)}`,
  cantTell: (reason) => `Not drawn: ${why(reason)}`, cantTellOf: (what, reason) => `Not drawn, the ${what}: ${why(reason)}`,
};
export const APPROACH_TABLE = { legend: { flown: 'Flown', atGate: 'At a gate', gate: 'Gate' }, gearDown: 'Gear down', head: ['Distance', 'Height', 'Speed', 'Sink rate', 'Flaps', 'Gear'] as const, gear: { down: 'down', up: 'up' }, none: 'Not recorded' };

// ---- The last approaches over each other

/** The nth approach from the newest, which comes in a little high and slows down late. */
export const approachAt = (n: number): LaneApproach => ({
  id: `a${n}`, touchdownSpeedKt: 136,
  points: Array.from({ length: 41 }, (_, i): ApproachPoint => {
    const nm = 10 - i / 4, off = n ? wave(n, nm) * 48 * Math.min(1, nm / 5) : 62 * Math.min(1, nm / 4), fast = n ? Math.max(0, (nm - 4.2 - wave(n, 1) * 0.7) * 8.4) : Math.max(0, (nm - 1.7) * 6);
    return { distanceNm: nm, heightFt: Math.round(nm * 318.44 + off), speedKt: Math.round(136 + fast + (nm > 0 && nm < 4 ? wave(n, nm * 3) : 0)), sinkFpm: 720, flaps: nm > 8.6 ? 1 : nm > 5.1 ? 2 : nm > 3.7 ? 3 : 4, gearDown: nm < 7.7 };
  }),
});
/** Ten approaches, the newest first. */
export const approaches: LaneApproach[] = Array.from({ length: 10 }, (_, n) => approachAt(n));
const signed = (n: number) => `${n > 0 ? '+' : n < 0 ? '-' : ''}${Math.abs(Math.round(n))}`;
export const LANES: Omit<ApproachLanesProps, 'approaches'> = {
  label: 'Height against a 3 degree path and speed above your touchdown speed over your last 10 approaches. 9 of 10 stay within 60 ft of the path from 4 NM.',
  height: { name: 'Height against a 3 degree path', note: 'geometric, to your touchdown point', scale: { from: -200, to: 200 }, zone: { from: -60, to: 60 }, side: [{ at: 175, text: '+200 ft' }, { at: 0, text: 'on path' }, { at: -175, text: '-200 ft' }], why: 'Not drawn for last night: no height was recorded.' },
  speed: { name: 'Speed above your own touchdown speed', scale: { from: -6, to: 60 }, zone: { from: -10, to: 10 }, side: [{ at: 50, text: '+50 kt' }, { at: 25, text: '+25' }, { at: 0, text: '0' }], say: { nm: 5.4, text: 'still slowing' }, why: 'Not drawn for last night: the touchdown speed was not recorded.' },
  gates: [{ feet: 1000, text: '1,000 ft', short: '1,000' }, { feet: 500, text: '500 ft', short: '500' }], ends: ['10 NM', 'runway'],
  config: { flaps: 'flaps', gear: 'gear', step: (n) => ({ text: n === 4 ? 'Flaps full' : `Flaps ${n}`, short: n === 4 ? 'full' : `${n}` }), gearDown: 'gear down', usual: { nm: 4.5, text: 'your usual landing flaps' } },
  head: 'Distance', say: { nm: (n) => `${n.toFixed(2)} NM`, height: (n) => `${signed(n)} ft`, speed: (n) => `${signed(n)} kt`, down: 'down', up: 'up', none: 'Not recorded', beyond: 'Beyond the drawing, at the farthest:', far: (who, value, at) => `${who} ${value} at ${at}` },
  signs: { newest: 'last night', before: 'your 9 before', zone: 'settled', gate: 'gate', gear: 'gear down', usual: 'usual landing flaps' }, empty: 'Your approaches show here after your first landing.',
};
/** The words at the 1,000 ft gate, as the page makes them. */
export const above = (a: LaneApproach) => { const at = atGate(a, 1000); return at && { nm: at.nm, text: `about ${Math.round(Math.abs(at.off) / 10) * 10} ft ${at.off > 0 ? 'above' : 'below'}` }; };

// ---- The days, the types, the evening and the airports

const CALENDAR = { weekdays: ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'], months: ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'] };
const some = (n: number, one: string) => (n ? [`${n} ${one}${n > 1 ? 's' : ''}`] : []);
const flownDay = ({ date, week, day }: DayAt): FlownDay[] => {
  const on = (day > 3 && (week * 7 + day * 5) % 11 < (day === 4 ? 6 : 3)) || (week * 3 + day) % 23 === 0, old = week < 24;
  if (!on) return [];
  const flights = old && week % 3 ? 0 : 1 + (week % 4 === 1 ? 1 : 0), imported = old && week % 3 !== 1 ? 1 + (day === 4 && week % 4 === 0 ? 1 : 0) : flights ? 0 : 1;
  return [{ date, flights, imported, name: `${+date.slice(8)} ${CALENDAR.months[+date.slice(5, 7) - 1]}`, held: [...some(flights, 'flight'), ...some(imported, 'imported session')].join(', ') }];
};
/** A year of days up to 10 January. */
export const year: Omit<DayGridProps, 'label' | 'press'> = { from: '2025-01-11', to: '2026-01-10', ...CALENDAR, days: daysOf('2025-01-11', '2026-01-10').flatMap(flownDay), head: ['Day', 'Flown'], signs: { flown: 'a day you flew', imported: 'an imported session', both: 'both on one day', more: 'two or more' } };

const strip = (id: string, name: string, usual: number, count: number, limit: number, firm: readonly number[] = []): StripType => {
  const values = [...Array.from({ length: count - firm.length }, (_, i) => +Math.min(1.5, Math.max(1.06, usual + wave(i + usual * 90, 4) * 0.22)).toFixed(2)), ...firm];
  return { id, name, landings: values.map((value) => ({ value, inBand: value <= 1.5, figure: `${value.toFixed(2)} G` })), median: { value: middle(values), figure: `${middle(values).toFixed(2)} G` }, limit: { at: limit, text: `hard ${limit}`, short: `${limit}` } };
};
export const types = [strip('jet', 'Example Twinjet', 1.29, 34, 2.2, [1.57, 1.71]), strip('prop', 'Example Prop', 1.24, 9, 2.2), strip('tri', 'Example Trijet', 1.36, 5, 1.8, [1.84])];
export const STRIPS = {
  label: 'G at touchdown of every landing by aircraft type: soft, good, firm, and from where it is hard', scale: { from: 1, to: 2.4 }, band: { from: 1.2, to: 1.5 }, zones: ['soft', 'good', 'firm', 'hard'] as const,
  head: ['Type', 'Your typical landing', 'Hard from', 'Every landing'] as const, none: 'Not recorded', signs: { in: 'soft or good', out: 'firm or hard', median: 'your typical landing' }, empty: 'Your first landing shows here.',
};

const piece = (word: string, minutes: number, kind: EveningPiece['kind'] = 'waypoint'): EveningPiece => ({ word, minutes, figure: `${minutes} min`, kind });
export const evening = [piece('Book', 2), piece('Plan', 3), piece('File', 1), piece('Start', 4), piece('Connect', 2, 'tool'), piece('Board', 12, 'pilot')];
export const EVENING = {
  label: 'From Dispatch at 18:08Z to off blocks at 18:32Z: book 2, plan 3, file 1, start 4, connect 2, board 12 minutes', head: ['Part', 'Time'] as const, empty: 'No flight from Dispatch to off blocks yet.',
  signs: { waypoint: "wayPoint's step", tool: 'waiting for a tool', services: 'services at the stand', pilot: 'your own time', unknown: 'not told apart', mark: 'a new plan' },
};
export const stamps = [['XEXB', 'cologne', '3 Jan'], ['XEXC', 'frankfurt', '27 Dec'], ['XEXD', 'airfield', '23 Nov'], ['XEXA', 'sofia', 'home']].map(([code, drawing, text]) => ({ code, drawing, text }));

export const TABLE: FigureTableProps = {
  label: 'Your types', head: ['Type', 'Flights', 'Touchdown', 'Last flown'], least: 560,
  rows: [
    { id: 'twin', name: 'Example Twinjet', beside: 'XTWN', cells: [{ text: '34' }, { text: '1.31 G', strong: true, under: '2 without G' }, { text: '10 Jan' }] },
    { id: 'prop', name: 'Example Prop', cells: [{ text: '9' }, { text: 'Not recorded', quiet: true }, { text: '3 Jan' }] },
  ],
};
