// An invented recorded flight for the scenes and the tests of the charts. Data only.
import type { ApproachPoint, ApproachWords, FlownApproach } from '../lib/approach.ts';
import type { HeightAt, ProfileChartProps } from '../data/ProfileChart.tsx';
import type { TrendPoint } from '../data/TrendLine.tsx';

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
export const LANDINGS = { label: (shown: number) => `G at touchdown of your last ${shown} landings`, band: { from: 1.2, to: 1.5, text: 'good, 1.2 to 1.5 G' }, scale: { from: 1.05, to: 1.65 }, head: ['Day', 'G at touchdown'] as const, press: 'example' };

// ---- The whole flight, in minutes

const way = (...all: [number, number | null][]): HeightAt[] => all.map(([at, height]) => ({ at, height }));
const clock = (minute: number) => `${10 + Math.floor(minute / 60)}:${String(minute % 60).padStart(2, '0')}Z`;
export const flownAt = (at: number) => {
  const after = flown.findIndex((p) => p.at >= at), b = flown[Math.max(after, 1)], a = flown[Math.max(after, 1) - 1], share = (at - a.at) / (b.at - a.at);
  return a.height === null || b.height === null || (at > 38 && at < 46) ? null : Math.round(a.height + (b.height - a.height) * share);
};
export const flown = way([3, 0], [8, 0], [14, 9000], [22, 22000], [26, 25000], [38, 25000], [46, 25000], [58, 25000], [70, 10000], [80, 2500], [85, 0], [91, 0]);
export const flight = {
  label: 'The height you flew over the height planned: climb to 25,000 ft, descent from 10:58Z', scale: { from: 0, to: 91 }, flown,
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
  from: 'XEXA', to: 'XEXB, 196 nm', lineWords: 'flown, the plan dotted, the real flight dashed',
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
  label: 'The approach from 10 nautical miles to the touchdown: path, speed, sink rate and configuration, with the gates.', lanes: { path: 'Path', speed: 'Speed', sink: 'Sink rate', configuration: 'Configuration' },
  number: (n) => grouped(Math.abs(Math.round(n))), ft: (n) => `${n} ft`, kt: (n) => `${n} kt`, fpm: (n) => `${n} ft/min`, nm: (n) => `${n} nm`, touchdown: 'Touchdown', atTouchdown: 'at touchdown',
  flaps: (position) => `Flaps position ${position}`, trend: { steady: 'steady', notSteady: 'not steady', slowing: 'still slowing', speeding: 'speeding up' },
  path: (_, g) => (g.checks.find((c) => c.id === 'path')!.ok === null ? null : 'On the glide path'), noPath: (reason) => `Against the path: not judged. ${why(reason)}`,
  cantTell: (reason) => `Not drawn: ${why(reason)}`, cantTellOf: (what, reason) => `Not drawn, the ${what}: ${why(reason)}`,
};
export const APPROACH_TABLE = { legend: { flown: 'Flown', atGate: 'At a gate', gate: 'Gate' }, gearDown: 'Gear down', head: ['Distance', 'Height', 'Speed', 'Sink rate', 'Flaps', 'Gear'] as const, gear: { down: 'down', up: 'up' }, none: 'Not recorded' };
