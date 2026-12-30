import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Debrief, FlightMoments, Moment } from '../../state.ts';
import { latest } from '../../testing/homeViews.ts';
import { momentsOf } from '../../testing/momentViews.ts';
import { heightLine } from '../../ui/lib/heightLine.ts';
import { lastFlight } from './last.ts';
import { nowOf, placesOf } from './minutes.ts';

const UP = 78, DOWN = 179, END = 185, HIGH = 36000;
interface Ends { left: number; met: number; until?: number; gap?: [number, number]; change?: (d: Debrief) => void }
const time = (d: Debrief, at: number) => new Date(Date.parse(d.start!.at!) + at * 60_000).toISOString();
/** An evening from a field to another one, both that high above the sea, with a reading every 15 s. `until`: it was not recorded any longer, and no landing was seen. */
function flight({ left, met, until, gap, change }: Ends) {
  let one!: Debrief;
  const feet = (at: number) => (at <= UP ? left : at >= DOWN ? met : Math.min(HIGH, left + (at - UP) * 1650, met + (DOWN - at) * 1250));
  const view = latest((d) => {
    d.profile = {
      gaps: gap ? [{ from: time(d, gap[0]), to: time(d, gap[1]) }] : [],
      points: Array.from({ length: (until ?? END) * 4 + 1 }, (_, i) => i / 4).filter((at) => !gap || at <= gap[0] || at >= gap[1]).map((at) => {
        const onGround = at <= UP || at >= DOWN, altitudeFt = feet(at);
        return { at: time(d, at), heightFt: onGround ? 0 : Math.max(0, altitudeFt - left), altitudeFt, pressureAltitudeFt: altitudeFt, onGround };
      }),
    };
    if (until) Object.assign(d.figures, { landedAt: null, onBlocksAt: null });
    change?.(d);
    one = d;
  });
  const slip = lastFlight(view)!.slip!, { figures } = one, whole = momentsOf({ ...one, figures: { ...figures, takeOffAt: figures.takeOffAt ?? time(one, UP), landedAt: figures.landedAt ?? time(one, DOWN), onBlocksAt: figures.onBlocksAt ?? time(one, END) } });
  const rows = whole.rows.filter((r) => r.minute <= (until ?? END)).map((r): Moment => (gap && r.minute > gap[0] && r.minute < gap[1] ? { ...r, height: null, ground: null } : { ...r, height: Math.round(feet(r.minute) / 100) * 100 }));
  const told: FlightMoments = { ...whole, rows }, places = placesOf(told, slip), line = heightLine(slip.flown);
  return { slip, line, places, feet, height: (i: number) => nowOf(told, places[i], slip.base).values.find((v) => v.id === 'height')! };
}
const steps = (from: number, to: number) => Array.from({ length: Math.round((to - from) * 10) + 1 }, (_, i) => from + i / 10);

test('risk 1: over a gap nothing is drawn or said, and the aircraft leaves the line', () => {
  const { slip, line, places, height } = flight({ left: 500, met: 500, gap: [110, 125] });
  for (const at of steps(110.1, 124.9)) assert.equal(line.at(at), null, `${at}`);
  assert.deepEqual([line.at(110), line.at(125), slip.notes.length], [HIGH - 500, HIGH - 500, 1]);
  places.forEach(({ at, over }, i) => assert.deepEqual([over === null, height(i).text === 'not known'], at > 110 && at < 125 ? [true, true] : [false, false], `${at}`));
  // A gap over the landing: no line leads to it.
  const landing = flight({ left: 500, met: 500, gap: [170, 181] });
  assert.deepEqual([landing.line.at(170)! > 9000, ...steps(170.1, 178.9).filter((at) => landing.line.at(at) !== null)], [true]);
});

test('risk 2: to a field 2,000 ft higher or 5,000 ft lower the line ends on the ground without a step, and so does the plan', () => {
  for (const [left, met] of [[500, 2500], [5000, 0], [500, 500]]) {
    const { slip, line, places, feet, height } = flight({ left, met, change: (d) => { d.plan!.fixes.forEach((f, i, all) => { f.altitudeFt = i ? i === all.length - 1 ? met : Math.max(f.altitudeFt!, met, left) : left; }); } }), of = `${left} to ${met}`;
    assert.deepEqual(slip.fields, [{ at: UP, feet: left }, { at: DOWN, feet: met }], of);
    assert.deepEqual([line.at(UP), line.at(DOWN), slip.plan[0].height, slip.plan.at(-1)!.height], [0, 0, 0, 0], of);
    const last = steps(DOWN - 3, DOWN).map((at) => line.at(at)!);
    last.forEach((h, i) => assert.ok(!i || (last[i - 1] > h && last[i - 1] - h < 150), `${of}: ${last[i - 1]} to ${h}`));
    for (const at of steps(DOWN - 2, DOWN - 0.1)) assert.ok(Math.abs(line.at(at)! - (feet(at) - met)) < 110, `${of}, ${at}: ${line.at(at)}, not ${feet(at) - met}`);
    // The value is the recorded one, and over the field it is about to reach.
    const at = (minute: number) => places.findIndex((p) => p.at === minute), words = (n: number) => `${n.toLocaleString('en-US')} ft`;
    const sea = Math.round((met + 2500) / 100) * 100, climb = Math.round((left + 1650) / 100) * 100;
    assert.deepEqual([height(at(DOWN - 2)), height(at(UP + 1))].map((h) => [h.text, h.under]), [[`about ${words(sea)}`, `above sea level, ${words(sea - met)} above the field`], [`about ${words(climb)}`, `above sea level, ${words(climb - left)} above the field`]], of);
    assert.deepEqual([height(at(DOWN - 3)).under, height(at(130)).under, height(places.length - 1).text, height(places.length - 1).under], ['above sea level', 'above sea level', 'on the ground', undefined], of);
  }
});

test('risk 3: without a landing the line stays over the field it left, goes to the last reading, and no field is said on the way down', () => {
  const { slip, line, places, height } = flight({ left: 1500, met: 0, until: 177 });
  assert.deepEqual([slip.fields, slip.notes, slip.flown.at(-1)], [[{ at: UP, feet: 1500 }], [], { at: 177, height: 1000 }]);
  assert.deepEqual([line.at(130), line.at(170), line.at(177.1)].map((h) => h && Math.round(h)), [HIGH - 1500, 9 * 1250 - 1500, null]);
  const at = (minute: number) => places.findIndex((p) => p.at === minute);
  assert.deepEqual([UP + 1, 177].map((minute) => height(at(minute)).under), ['above sea level, 1,700 ft above the field', 'above sea level']);
});

test('a start of descent after the last reading is not marked', () => {
  const mark = (until: number) => flight({ left: 500, met: 500, until }).slip.mark?.kind;
  assert.deepEqual([mark(177), mark(150)], ['stretch', undefined]);
});

test('the altitude is said not to be recorded only where none was, and back at the stand the aircraft is on the ground', () => {
  const back = flight({ left: 500, met: 500, until: 70, change: (d) => { d.figures.takeOffAt = null; } });
  assert.deepEqual([back.slip.flown, back.slip.notes], [[], []]);
  assert.ok(back.places.every((p) => p.over === 0));
  const blind = flight({ left: 500, met: 500, change: (d) => { for (const p of d.profile.points) p.altitudeFt = p.heightFt = null; } });
  assert.deepEqual([blind.slip.flown, blind.slip.notes], [[], ['The altitude of this flight was not recorded.']]);
  // Picked up in the air: over the field where it landed.
  const air = flight({ left: 0, met: 700, change: (d) => { d.figures.takeOffAt = null; d.profile.points = d.profile.points.filter((p) => p.at > time(d, 100)); } });
  assert.deepEqual([air.slip.fields, air.line.at(DOWN), Math.round(air.line.at(130)!), air.slip.notes], [[{ at: DOWN, feet: 700 }], 0, HIGH - 700, []]);
});

test('wheels on the ground on the way stand on the ground in the drawing, however high that field lies', () => {
  const { slip, line } = flight({ left: 500, met: 5500, change: (d) => { for (const p of d.profile.points) if (p.at >= time(d, 99) && p.at <= time(d, 101)) Object.assign(p, { altitudeFt: 1200, heightFt: 0, onGround: true }); } });
  assert.deepEqual([line.at(99), line.at(100), line.at(101), slip.fields.length], [0, 0, 0, 11]);
});
