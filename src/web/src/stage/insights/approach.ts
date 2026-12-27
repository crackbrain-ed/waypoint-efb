// The last approaches in depth: height and speed on one axis from 10 nm to the runway, the flaps and the gear of the newest, what they show, and
// the gates. Path, gear and landing flaps are said as today; the speed by a rule of its own. What was not recorded says so and is never a zero.
import { APPROACH_METHOD, atGate, gatesText, lanes, nm, oneType, speedOf } from '../../approaches.ts';
import { dayText, plural, shareText } from '../../insights.ts';
import type { ApproachesView, FlownApproach, Insights } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { gateOf } from './last20.ts';
import { measuredBy } from './measured.ts';

/** Settled is within so many knots of the flight's own touchdown speed. */
const SETTLED_KT = 10;
/** Fewer approaches before the newest don't say what is usual of the speed. */
const USUAL_FROM = 5;
const LAST = 20;

export const words = {
  back: 'Insights', title: 'Is your approach repeatable?', unread: "Couldn't read your approaches.", again: 'Read again', reads: 'What it shows', few: 'Too little was recorded to say.',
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

/** The question, its sentence and the line under it, also while the approaches are read. */
export function headOf(flown: ApproachesView | null): { sub: string | null; line: string } {
  const count = flown?.approaches.length ?? 0, left = flown && count > 0 ? flown.leftOut : 0;
  return {
    sub: count > 1 ? `Your last ${count} approaches on one axis. Where the lines meet early, you are settled early.` : count ? 'One approach so far. The next ones are drawn over it.' : null,
    line: [count ? oneType(flown!.approaches) : null, 'from 10 NM to the runway', left > 0 && `${plural(left, 'flight')} left out: no approach was recorded`].filter(Boolean).join(' · '),
  };
}
/** In place of the drawing before the first approach. */
export const noneSay = (leftOut: number) => `${chart.empty}${leftOut ? ` ${plural(leftOut, 'flight')} without a recorded approach.` : ''}`;

/** The drawing and what it shows. Null without an approach. */
export function inDepth({ approaches }: ApproachesView, today: string) {
  const [newest] = approaches;
  if (!newest) return null;
  const all = lanes(approaches, today), before = approaches.length - 1, day = all.name === 'Tonight' || all.name === 'Last night' ? all.name.toLowerCase() : all.name;
  const speed = speedRead(approaches, all.name), notDrawn = `Not drawn for ${day}`;
  return {
    label: `${all.label}${approaches.some((a) => speedOf(a).length) ? ' Under it the speed above your own touchdown speed.' : ''} ${all.configuration}`,
    height: { say: all.say && { nm: atGate(newest, 1000)!.nm, text: all.say.text }, why: `${notDrawn}: no height was recorded.` },
    speed: { why: `${notDrawn}: ${newest.touchdownSpeedKt === null ? 'the touchdown speed was not recorded' : 'no speed was recorded'}.` },
    config: {
      flaps: 'flaps', gear: 'gear', gearDown: 'gear down', usual: all.usualFlaps === null ? null : { nm: all.usualFlaps, text: 'your usual landing flaps' },
      why: all.missing.length ? [`${notDrawn}. ${all.missing.join(' ')}`] : [],
    },
    signs: { newest: day, before: before === 1 ? 'the one before' : `your ${before} before`, zone: 'settled', gate: 'gate', gear: 'gear down', usual: 'your usual landing flaps' },
    reads: [...all.reads.map(({ icon, strong, text }) => ({ icon, name: strong, text: text[0].toUpperCase() + text.slice(1) })), ...(speed ? [{ icon: 'target', name: 'Speed.', text: speed }] : [])],
  };
}

/** The gates of the last 20 flights, the oldest first. Null without a flight. */
export function gatesOf(view: Insights) {
  const rows = view.logbook.slice(0, LAST), shown = [...rows].reverse();
  if (!rows.length) return null;
  const row = (id: string, name: string, short: string, of: (r: (typeof rows)[number]) => boolean | null) => ({ id, name, short, values: shown.map((r) => gateOf(of(r))) });
  const both = [row('1000', '1,000 ft', '1,000', (r) => r.stable1000), row('500', '500 ft', '500', (r) => r.stable500)];
  const counted = both.map(({ name, values }) => { const told = values.filter((v) => v !== 'none'); return told.length ? `stable at ${name} on ${told.filter((v) => v === 'yes').length} of ${told.length}` : `${name} not recorded`; });
  return {
    title: rows.length === 1 ? 'Gates' : `Gates, last ${rows.length}`, say: gatesText(rows), label: `Gates: ${counted.join(', ')}`, flights: shown.map((r) => ({ id: r.id, name: dayText(r.date, view.today) })), rows: both,
    head: 'Day', words: { yes: 'stable', not: 'not yet stable', none: 'not recorded' }, newest: 'the last flight', empty: chart.empty,
  };
}

export const howApproach = (view: Insights) => ({ title: 'Your approach', measure: measuredBy(view, `${APPROACH_METHOD} Speed is above that flight's own touchdown speed, and settled within ${SETTLED_KT} kt of it.`) });
export const howGates = (view: Insights) => ({
  title: 'Stable approaches',
  measure: measuredBy(view, `Each approach is judged at 1,000 ft and at 500 ft above your touchdown point. A small point means not recorded.${view.you.stable.judged ? ` ${shareText(view.you.stable)} were stable at 1,000 ft.` : ''}`),
});
