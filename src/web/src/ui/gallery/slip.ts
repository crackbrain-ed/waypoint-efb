// Invented evenings for the scene and the test of EveningSlip. Data only.
import type { EveningSlipProps, SlipMark, SlipMoment, SlipStream, SlipWords } from '../data/EveningSlip.tsx';

const two = (n: number) => `${n}`.padStart(2, '0');
const clock = (minute: number) => { const m = 18 * 60 + 43 + minute; return `${two(Math.floor(m / 60) % 24)}:${two(m % 60)}Z`; };
const long = (minutes: number) => (minutes < 60 ? `${minutes} min` : `${Math.floor(minutes / 60)}:${two(minutes % 60)} h`);
const apart = (minutes: number) => (minutes ? `${minutes > 0 ? '+' : '\u2212'}${Math.abs(minutes)}` : 'as planned');
const against = (minutes: number) => (minutes ? `${Math.abs(minutes)} min ${minutes > 0 ? 'more' : 'less'} than planned.` : 'As planned.');
const late = (minutes: number) => (minutes ? `${Math.abs(minutes)} min ${minutes > 0 ? 'late' : 'early'}` : 'on time');

/** Up, level and down again between two minutes. `down`: so many minutes later it starts down. */
function way(from: number, to: number, high: number, down = 0) {
  const climb = Math.min(24, (to - from) * 0.3), descent = Math.min(26, (to - from) * 0.33) - down, soft = (t: number) => t * t * (3 - 2 * t);
  const steps = Array.from({ length: 25 }, (_, i) => i / 24);
  return [...steps.map((t) => ({ at: from + t * climb, height: Math.round(high * soft(t)) })), ...steps.map((t) => ({ at: to - descent + t * descent, height: Math.round(high * soft(1 - t)) }))];
}

/** The minutes of the four parts, planned and flown, and how high. */
export interface Evening { plan: [number, number, number, number]; flown: [number, number, number, number]; high?: number; down?: number }
const NAMES = ['Dispatch to off blocks', 'Taxi out', 'Air time', 'Taxi in'];
export function slip({ plan, flown, high = 36000, down = 0 }: Evening): Omit<EveningSlipProps, 'value' | 'press' | 'onPick'> {
  const along = (parts: number[]) => parts.reduce<number[]>((all, m) => [...all, all.at(-1)! + m], [0]), [p, y] = [along(plan), along(flown)], off = flown.map((m, i) => m - plan[i]), sizes = off.map(Math.abs);
  const [before, out, air, back] = NAMES.map((name, i): SlipWords => ({ name, figure: i === 2 ? long(flown[i]) : `${flown[i]} min`, difference: apart(off[i]), say: i ? `${name}: ${against(off[i])}` : `Off blocks ${late(off[0])}.` }));
  return {
    label: 'The evening from Dispatch to on stand, yours under the plan.',
    moments: ['Dispatch', 'Off blocks', 'Take-off', 'Landing', 'On stand'].map((name, i): SlipMoment => ({ name, plan: p[i], flown: y[i], planTime: i ? clock(p[i]) : 'as yours', time: clock(y[i]) })) as unknown as EveningSlipProps['moments'],
    flown: way(y[2], y[3], high, down), plan: way(p[2], p[3], high),
    rails: { plan: 'Plan', flown: 'You' }, head: ['Moment', 'Plan', 'You'], cities: { from: 'sofia', to: 'airfield' },
    parts: { before, out, air, in: back, stand: { name: 'On stand', figure: late(y[4] - p[4]), say: `${NAMES.map((name, i) => `${i ? name.toLowerCase() : name} ${apart(off[i])}`).join(', ')}.` } },
    partsLabel: 'Parts of the evening', here: (['before', 'out', 'air', 'in'] as const)[sizes.indexOf(Math.max(...sizes))],
    early: 'Off blocks was planned before you pressed Dispatch, so the plan begins there.', signs: { flown: 'you', plan: 'plan', mark: 'what was different' }, empty: 'No evening from Dispatch to on stand yet.',
  };
}

/** 1:41 h of air time, off blocks 15 min late. */
export const EVENING_1: Evening = { plan: [49, 12, 105, 5], flown: [64, 14, 101, 6], down: 6 };
/** It started down 6 min after the plan's point, and was at 1,000 ft 3 min before the landing. */
export const LATE_DOWN: SlipMark = { kind: 'stretch', plan: 153, flown: 159, height: 36000, text: '6 min late', said: '6 min late into the descent.' };
export const FAST: SlipMark = { kind: 'point', at: 176, height: 1000, said: '22 kt above your touchdown speed at 1,000 ft.' };
export const SHORT: Evening = { plan: [30, 6, 33, 4], flown: [28, 5, 35, 3], high: 14000 };
/** 3 h in the air with short taxis, and 40 min. */
export const USUAL: Evening = { plan: [40, 12, 174, 5], flown: [45, 12, 180, 5], down: 6 };
export const HOP: Evening = { plan: [40, 11, 37, 6], flown: [38, 12, 40, 6], high: 19000 };
/** Stopped in the cruise, 170 min after Dispatch. */
export function stopped(): ReturnType<typeof slip> {
  const all = slip({ plan: [40, 12, 180, 6], flown: [40, 12, 186, 6], high: 35000 }), end = 170, lost = (words: SlipWords): SlipWords => ({ name: words.name, figure: 'not known', say: 'The end was not seen.' });
  return {
    ...all, end, here: 'air', moments: all.moments.map((m, i) => (i > 2 ? { ...m, flown: null, time: 'not known' } : m)) as unknown as EveningSlipProps['moments'], flown: [...all.flown.filter((p) => p.at < end), { at: end, height: 35000 }],
    parts: { ...all.parts, air: lost(all.parts.air), in: lost(all.parts.in), stand: null },
  };
}
export const LONG: Evening = { plan: [40, 14, 545, 8], flown: [39, 13, 540, 9] };

/** The wind of the first evening: `side` -1 from ahead, 1 from behind. The 8 knots at both ends and 10 to 16 on the way. */
const windOn = (side: 1 | -1): SlipStream['wind'] => Array.from({ length: 21 }, (_, i) => ({ at: 78 + i * 5.05, kt: side * Math.round(8 + Math.min(1, i / 4, (20 - i) / 4) * (5 + 3 * Math.cos((i / 10) * Math.PI))) }));
const WIND = 'the wind on the way: wider and quicker is stronger';
/** Rough air that was told and came, and ATC at both ends. */
export const AHEAD: SlipStream = {
  wind: windOn(-1), most: { at: 98.2, text: '16 kt ahead at most', short: '16 kt ahead' }, told: { from: 118, to: 131, text: 'rough air told, came' }, met: [{ from: 120, to: 129 }], atc: [{ from: 78, to: 104 }, { from: 143, to: 179 }],
  signs: { wind: WIND, told: 'rough air told', met: 'rough air met', atc: 'ATC online' }, said: 'The wind along the way was 16 kt ahead at most. Rough air was told and came.',
};
/** Rough air nobody told, and one that did not come; nothing of the wind is known from 126 to 134. */
export const HOLE: SlipStream = {
  ...AHEAD, wind: [...windOn(1).filter((w) => w.at < 126), { at: 126, kt: null }, { at: 134, kt: null }, ...windOn(1).filter((w) => w.at > 134)], most: { at: 98.2, text: '16 kt behind at most', short: '16 kt behind' },
  told: { from: 136, to: 150, text: 'rough air told, did not come' }, met: [{ from: 100, to: 104, text: 'rough air came, not told' }], atc: [], signs: { wind: WIND, told: 'rough air told, did not come', met: 'rough air met, not told' }, said: 'The wind along the way was 16 kt behind at most.',
};

/** Nothing was recorded, and there was no plan. */
export function unknown(): ReturnType<typeof slip> {
  const all = slip(EVENING_1), lost = (words: SlipWords): SlipWords => ({ name: words.name, figure: 'not known', say: 'Nothing was recorded.' }), { before, out, air, in: back } = all.parts;
  return { ...all, moments: all.moments.map((m) => ({ ...m, plan: null, flown: null, time: 'not known', planTime: 'not known' })) as unknown as EveningSlipProps['moments'], flown: [], plan: [], parts: { before: lost(before), out: lost(out), air: lost(air), in: lost(back), stand: null }, here: null };
}

/** The same evening without a time of off blocks, and with a gap in the track: two parts and the sum can't be told. */
export function broken(): ReturnType<typeof slip> {
  const all = slip(EVENING_1), lost = (words: SlipWords): SlipWords => ({ name: words.name, figure: 'not known', say: 'Off blocks was not recorded.' });
  return {
    ...all, moments: all.moments.map((m, i) => (i === 1 ? { ...m, flown: null, time: 'not known' } : m)) as unknown as EveningSlipProps['moments'], flown: all.flown.map((p, i) => (i > 6 && i < 14 ? { ...p, height: null } : p)),
    parts: { ...all.parts, before: lost(all.parts.before), out: lost(all.parts.out), stand: null }, here: 'air',
  };
}
