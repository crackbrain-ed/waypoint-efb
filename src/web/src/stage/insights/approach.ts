// The last approaches in depth: height and speed on one axis from 10 nm to the runway, the flaps and the gear of the newest, what they show, and
// the gates with what was out at them. Path, gear and landing flaps are said as today; the speed by a rule of its own. What was not recorded says so and is never a zero.
import { APPROACH_METHOD, atGate, gatesText, lanes, nm, oneType, pathOf, speedOf, USUAL_FROM, usualOf } from '../../approaches.ts';
import { dayText, plural, routeText, shareText } from '../../insights.ts';
import { READ_AGAIN } from '../../phrases.ts';
import type { ApproachesView, Asked, BandLane, CheckId, FlownApproach, Gate, GatesOn, Insights, PageFlight, StablePage } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { answerIn } from './answers.ts';
import { OUT } from './answers/stable.ts';
import { capital } from './answers/words.ts';
import { gateOf } from './last20.ts';
import { measuredBy } from './measured.ts';

/** Settled is within so many knots of the flight's own touchdown speed. */
const SETTLED_KT = 10;
/** So many approaches are read: the newest, and the 20 that make its usual. */
export const READ = 21;
/** Of a longer range so many gates are drawn, the newest: more points lie on each other. */
export const MOST = 50;
/** The range whose approaches are asked for as a band. Its usual is in the last 20. */
export const wideOf = (choice: Asked | null): { range: '50' | 'all' } | null => (choice && choice.range !== '20' && choice.range !== null && choice.flights > 20 ? { range: choice.range } : null);
/** The lanes of a band, and what it is called: never the usual. Null: too few approaches for one, which are drawn as they are. */
function bandOf({ band }: ApproachesView) {
  const lanes = band && [band.height, band.speed].filter((l) => l.points.some((p, i) => p.from !== null && (l.points[i + 1]?.from ?? null) !== null));
  if (!band || !lanes?.length) return null;
  const counts = lanes.map((l) => l.approaches).sort((a, b) => a - b), n = formatNumber(band.flights), every = band.range === 'all', least = formatNumber(counts[0]), most = formatNumber(counts.at(-1)!);
  const lane = ({ points }: BandLane) => (points.length ? points.map(({ nm: at, from, to }) => ({ nm: at, usual: from === null || to === null ? null : { from, to } })) : null);
  return { name: counts[0] === band.flights ? `${every ? 'all' : 'your last'} ${n} approaches` : `${least === most ? '' : `${least} to `}${most} of ${every ? '' : 'your last '}${n} approaches`, height: lane(band.height), speed: lane(band.speed) };
}

export const words = {
  title: 'Approach in depth', unread: "Couldn't read your approaches.", again: READ_AGAIN, reads: 'What it shows', few: 'Too little was recorded to say.', out: 'What was out', open: 'Open this flight',
};
/** The words and the scales of the drawing. */
export const chart = {
  height: { name: 'Height against a 3 degree path', note: 'geometric, to your touchdown point', scale: { from: -200, to: 200 }, zone: { from: -60, to: 60 }, side: [{ at: 175, text: '+200 ft' }, { at: 0, text: 'on path' }, { at: -175, text: '-200 ft' }] },
  speed: { name: 'Speed above your own touchdown speed', scale: { from: -6, to: 60 }, zone: { from: -SETTLED_KT, to: SETTLED_KT }, side: [{ at: 50, text: '+50 kt' }, { at: 25, text: '+25' }, { at: 0, text: '0' }] },
  gates: [{ feet: 1000, text: '1,000 ft', short: '1,000' }, { feet: 500, text: '500 ft', short: '500' }], ends: ['10 NM', 'runway'] as [string, string], head: 'Distance', empty: 'Your approaches show here after your first landing.',
};
const signed = (n: number) => { const whole = Math.round(n); return `${whole > 0 ? '+' : whole < 0 ? '-' : ''}${formatNumber(Math.abs(whole))}`; };
/** What the drawing writes of a value. */
export const written = {
  step: (position: number) => ({ text: `Flaps position ${position}`, short: `F${position}` }),
  say: { nm: (at: number) => `${at.toFixed(2)} NM`, height: (feet: number) => `${signed(feet)} ft`, speed: (knots: number) => `${signed(knots)} kt`, down: 'down', up: 'up', none: 'Not recorded', beyond: 'Beyond the drawing, at the farthest:', far: (who: string, value: string, at: string) => `${who} ${value} at ${at}` },
};

/**
 * From where on the speed stayed within 10 kt of the flight's own touchdown speed; 0 when it never did before the runway. Null when it can't be
 * told: no touchdown speed, no speed near the runway, or the change was inside a gap.
 */
export function speedSettledAt(a: Pick<FlownApproach, 'touchdownSpeedKt' | 'points'>): number | null {
  const points = speedOf(a), before = points.slice(0, -1), last = before.map((p) => p.value === null || Math.abs(p.value) > SETTLED_KT).lastIndexOf(true);
  if (!before.length || before.at(-1)!.value === null || (last >= 0 && before[last].value === null)) return null;
  return points[last + 1].nm;
}

/** Of an even count the later one: it is a place where one of them was settled. */
const usually = (told: number[]) => [...told].sort((a, b) => a - b)[Math.floor((told.length - 1) / 2)];

function speedRead([newest, ...before]: FlownApproach[], name: string): string | null {
  const told = before.map(speedSettledAt).filter((v) => v !== null), often = told.length < USUAL_FROM ? 0 : usually(told), now = speedSettledAt(newest);
  if (!often) return now === null ? null : now ? `${name} settled by ${nm(now)}.` : `${name} not settled before the runway.`;
  return `Usually settled by ${nm(often)}.${now === null ? '' : now ? ` ${name} by ${nm(now)}.` : ` ${name} not before the runway.`}`;
}

/** How many approaches before the newest make each band that is drawn, the fewest first. None: all of them are lines. */
const inBands = (approaches: readonly FlownApproach[]) => [pathOf, speedOf].map((of) => approaches.slice(1).map(of).filter((line) => line.filter((p) => p.value !== null).length > 1)).filter(usualOf).map((lines) => lines.length).sort((a, b) => a - b);

/** The question, its sentence and the line under it, also while the approaches are read. */
export function headOf(flown: ApproachesView | null): { sub: string | null; line: string } {
  const band = flown && bandOf(flown), count = flown?.approaches.length ?? 0, left = flown && count > 0 ? flown.leftOut : 0;
  return {
    sub: band ? `${capital(band.name)} on one axis. Where the band gets narrow early, you are settled early.` : count > 1 ? `Your last ${count} approaches on one axis. Where ${inBands(flown!.approaches).length ? 'your usual gets narrow' : 'the lines meet'} early, you are settled early.` : count ? 'One approach so far. The next ones are drawn over it.' : null,
    line: [count ? oneType(flown!.approaches) : null, 'from 10 NM to the runway', left > 0 && `${plural(left, 'flight')} left out: no approach was recorded`, flown?.band?.toGo && `${plural(flown.band.toGo, 'approach', 'approaches')} still being worked out`].filter(Boolean).join(' · '),
  };
}
/** In place of the drawing before the first approach. */
export const noneSay = (leftOut: number) => `${chart.empty}${leftOut ? ` ${plural(leftOut, 'flight')} without a recorded approach.` : ''}`;

/** The drawing and what it shows. Null without an approach. */
export function inDepth(view: ApproachesView, today: string) {
  const { approaches } = view, [newest] = approaches;
  if (!newest) return null;
  // Of a longer range only the band is: what is usual stays that of the 20 before the newest.
  const wide = bandOf(view), all = lanes(approaches, today), before = approaches.length - 1, day = all.name === 'Tonight' || all.name === 'Last night' ? all.name.toLowerCase() : all.name;
  const flown = inBands(approaches), usual = wide ? wide.name : flown.length ? `your usual, ${flown[0] === flown.at(-1) ? '' : `${flown[0]} to `}${flown.at(-1)} approaches` : null;
  const speed = speedRead(approaches, all.name), notDrawn = `Not drawn for ${day}`;
  return {
    band: wide && { height: wide.height, speed: wide.speed },
    label: `${all.label}${approaches.some((a) => speedOf(a).length) ? ' Under it the speed above your own touchdown speed.' : ''}${usual ? ` Behind it ${usual}.` : ''} ${all.configuration}`,
    height: { say: all.say && { nm: atGate(newest, 1000)!.nm, text: all.say.text }, why: `${notDrawn}: no height was recorded.` },
    speed: { why: `${notDrawn}: ${newest.touchdownSpeedKt === null ? 'the touchdown speed was not recorded' : 'no speed was recorded'}.` },
    config: {
      flaps: 'flaps', gear: 'gear', gearDown: 'gear down', usual: all.usualFlaps === null ? null : { nm: all.usualFlaps, text: 'your usual landing flaps' },
      why: all.missing.length ? [`${notDrawn}. ${all.missing.join(' ')}`] : [],
    },
    signs: { newest: day, before: before === 1 ? 'the one before' : `your ${before} before`, ...(usual && { band: { key: usual, far: wide ? 'the edge of the band' : 'the edge of your usual' } }), zone: 'settled', gate: 'gate', gear: 'gear down', usual: 'your usual landing flaps' },
    reads: [...all.reads.map(({ icon, strong, text }) => ({ icon, name: strong, text: text[0].toUpperCase() + text.slice(1) })), ...(speed ? [{ icon: 'target', name: 'Speed.', text: speed }] : [])],
    /** Where the drawing has more than the usual rests on. */
    over: wide ? `What is usual is told from the ${READ - 1} approaches before the last one.` : null,
  };
}

/** The day and the way of a flight: "22 Dec, XEXB to XEXA". */
export const flightName = ({ date, from, to }: PageFlight, today: string) => [dayText(date, today), routeText(from, to)].filter(Boolean).join(', ');
const feetText = ({ feet }: Gate) => `${formatNumber(feet)} ft`;
/** What could be read and was not inside its limit. */
const outAt = (gate: Gate) => gate.checks.filter((c) => c.ok === false).map((c) => c.id);

/** One flight at its gates, for the sentence of the chosen one. */
function gatesOn({ gates, goneAround }: GatesOn): string {
  const around = goneAround ? '. A go-around was flown' : '';
  if (gates.length > 1 && gates.every((g) => g.stable)) return `stable at ${gates.map((g) => (g === gates.at(-1) ? feetText(g) : formatNumber(g.feet))).join(' and ')}${around}`;
  return gates.map((g) => (g.stable === null ? `${feetText(g)} not recorded` : g.stable ? `stable at ${feetText(g)}` : `at ${feetText(g)} ${outAt(g).map((id) => OUT[id]).join(', ') || 'not yet stable'}`)).join('; ') + around;
}

/** The gates of the last flights with this type. Null without one. */
export function gatesOf({ flights: all }: Pick<StablePage, 'flights'>, view: Insights, every = false) {
  if (!all.length) return null;
  const flights = all.slice(-MOST);
  const at = (one: GatesOn, feet: number) => one.gates.find((g) => g.feet === feet)?.stable ?? null;
  const row = (feet: number, name: string, short: string) => ({ id: `${feet}`, name, short, values: flights.map((f) => gateOf(at(f, feet))) });
  const both = [row(1000, '1,000 ft', '1,000'), row(500, '500 ft', '500')];
  const counted = both.map(({ name, values }) => { const told = values.filter((v) => v !== 'none'); return told.length ? `stable at ${name} on ${told.filter((v) => v === 'yes').length} of ${told.length}` : `${name} not recorded`; });
  return {
    title: flights.length === 1 ? 'Gates' : flights.length < all.length ? `Gates, the newest ${flights.length} of ${formatNumber(all.length)}` : `Gates, ${every ? 'all' : 'last'} ${flights.length}`, say: [gatesText(all.map((f) => ({ stable1000: at(f, 1000) }))), landedSay(view)].filter(Boolean).join(' '), label: `Gates: ${counted.join(', ')}`,
    flights: flights.map((f) => ({ id: f.id, name: flightName(f, view.today), said: gatesOn(f) })), rows: both,
    head: 'Flight', words: { yes: 'stable', not: 'not yet stable', none: 'not recorded' }, newest: 'the last flight', empty: chart.empty,
  };
}

/** How often it was not stable at 500 ft and landed all the same, and how often gone around, each over the flights that tell it. */
function landedSay(view: Insights): string {
  const answer = answerIn(view, 'stable'), values = answer?.id === 'stable' ? answer.values : null;
  if (!values) return '';
  const told = (n: number, known: number) => (known ? `${n || 'none'} of ${known}` : 'not recorded');
  return `Not stable at 500 ft and landed all the same: ${told(values.notAt500, values.known500)}. Gone around: ${told(values.goneAround, values.knownGoAround)}.`;
}

const INSIDE: Record<CheckId, string> = { speed: 'speed', sink: 'sink rate', sinkSteady: 'steady sink rate', flaps: 'landing flaps', gear: 'gear', path: 'glide path and localiser' };
/** What was out at each gate of the last flight, in a sentence for each. The speed and the sink rate with their figures where the debrief has them. */
export function outOf({ flights }: Pick<StablePage, 'flights'>, { home: { latest } }: Pick<Insights, 'home'>): string[] {
  const newest = flights.at(-1);
  return (newest?.gates ?? []).map((gate) => {
    const at = `At ${feetText(gate)}`, names = (ok: boolean | null) => gate.checks.filter((c) => c.ok === ok).map((c) => c.id), [out, inside, unknown] = [names(false), names(true), names(null)];
    if (!gate.checks.length || unknown.length === gate.checks.length) return `${at} nothing was recorded.`;
    const own = latest?.id === newest!.id ? latest : null, figure = (key: string) => own?.metrics[`gate${gate.feet}.${key}`]?.value ?? null, change = figure('speedChange'), sink = figure('sink'), most = own?.limits?.speedChangeKt;
    const said = (id: CheckId) => (id === 'speed' && change !== null && most !== undefined && Math.round(Math.abs(change)) > most ? `the speed changed by ${formatNumber(Math.abs(change))} kt where ${most} is the most` : id === 'sink' && sink !== null ? `${OUT.sink}, ${formatNumber(sink)} ft/min` : OUT[id]);
    const rest = inside.map((id) => (id === 'sink' && sink !== null ? `sink rate ${formatNumber(sink)} ft/min` : INSIDE[id])).join(', '), missing = unknown.length ? ` ${capital(unknown.map((id) => INSIDE[id]).join(', '))} not recorded.` : '';
    if (!out.length) return `${at} all ${unknown.length ? 'that was recorded ' : ''}was inside.${missing}`;
    return `${at} ${out.map(said).join(', ')}.${rest ? ` The rest was inside: ${rest}.` : ''}${missing}`;
  });
}

export const howApproach = (view: Insights) => ({ title: 'Your approach', measure: measuredBy(view, `${APPROACH_METHOD} Speed is above that flight's own touchdown speed, and settled within ${SETTLED_KT} kt of it. Your usual is told from ${USUAL_FROM} approaches before the last one. At each distance the band leaves out the highest and the lowest value, two of each from 20 values on.`) });
export const howGates = (view: Insights) => ({
  title: 'Stable approaches',
  measure: measuredBy(view, `Each approach is judged at 1,000 ft and at 500 ft above your touchdown point. A small point means not recorded.${view.you.stable.judged ? ` ${shareText(view.you.stable)} were stable at 1,000 ft.` : ''}`),
});
