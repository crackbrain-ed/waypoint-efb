import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { LineModel } from '../../stage/linePlace.ts';
import { flight, STAGES } from '../gallery/flight.ts';
import { between, drawnOf, glides, hang, heightOf, heldPitch, layoutOf, meet, said, stretchNow, track, viewOf, type Box, type Hanging, type LinePicture, type PlacedStop, type Size } from './geometry.ts';

/** The room of the line in the page at the five sizes, and one narrower than any phone. */
const ROOMS: Size[] = [{ width: 1192, height: 384 }, { width: 936, height: 352 }, { width: 1304, height: 398 }, { width: 712, height: 864 }, { width: 390, height: 364 }, { width: 320, height: 364 }];
const hanging = (steps: (typeof STAGES)[string]['steps']): Hanging | null => (steps ? { under: steps.under, height: steps.steps.length * 28 + (steps.before ? 28 : 0) + (steps.steps.some((s) => s.press) ? 72 : 0), width: 28 + Math.max(...steps.steps.map((s) => s.name.length)) * 8.6 } : null);
const laid = (p: LinePicture, size: Size, h: Hanging | null = null) => { const now = drawnOf(p), v = viewOf(p, now, size, h); return { now, v, all: layoutOf(p, now, v, h) }; };
const wide = (text: string) => text.length * 7.1;
const wordsOf = ({ stop, look, wordsX, wordY, timeY }: PlacedStop): Box | null => { const k = Math.max(wide(stop.label), wide(stop.note ?? '')) / 2; return look === 'dot' ? null : { left: wordsX - k, right: wordsX + k, top: wordY - 12, bottom: timeY + 5 }; };

test('the picture of the stage model fits the line: only a time has to become words', () => {
  const taken = (m: LineModel): LinePicture => ({ ...m, nodes: m.nodes.map((n) => ({ ...n, time: n.time?.at ?? null })) });
  const p = taken({ nodes: [{ id: 'to', at: 1, icon: 'takeoff', label: 'Take-off', note: null, time: { at: '10:07Z', kind: 'seen' }, state: 'done', above: false }], start: 0, heights: [], stretches: [], marks: [], aircraft: { at: 1, placed: true, pitch: 0, type: 'A320', gear: true, dim: false }, camera: { from: -1, to: 5, rise: 0.75 } });
  assert.equal(laid(p, ROOMS[0]).all.stops.length, 1);
});

test('risk 1: on its way to a reading the aircraft is never ahead of the newest one, and ends on it exactly', () => {
  const was = drawnOf(flight(6.2, [4, 11.9, 0.75])), now = drawnOf(flight(6.9, [4.5, 12, 0.7], { pitch: 1.1 }));
  let last = was.at;
  for (let i = 0; i <= 200; i++) {
    const { at } = between(was, now, i / 160);
    assert.ok(at >= last && at <= now.at, `${at} after ${last}`);
    last = at;
  }
  assert.deepEqual(between(was, now, 1), now);
  assert.deepEqual(between(was, now, 7), now);
});

test('risk 1: no glide back, none for an aircraft that is not placed, none for what nobody sees', () => {
  const was = drawnOf(flight(6.2, [4, 11.9, 0.75])), at = (x: number) => ({ ...was, at: x });
  assert.equal(glides(was, at(6.9), true, 1000), true);
  assert.equal(glides(was, at(6.1), true, 1000), false);
  assert.equal(glides(was, at(6.9), false, 1000), false);
  assert.equal(glides(was, at(6.2001), true, 1000), false);
  assert.equal(glides(was, at(6.9), true, 0), false);
});

test('what was flown ends at the aircraft while it glides', () => {
  assert.deepEqual(stretchNow({ from: 0, to: 6.9, kind: 'flown' }, 6.9, 6.4), { from: 0, to: 6.4, kind: 'flown' });
  assert.deepEqual(stretchNow({ from: 6.9, to: 9, kind: 'aheadAtc' }, 6.9, 6.4).from, 6.4);
});

test('the pitch is held between 5 down and 12 up, and one that is no number is level', () => {
  assert.deepEqual([70, 12, 5.3, -5, -70, NaN, Infinity].map(heldPitch), [12, 12, 5.3, -5, -5, 0, 0]);
});

test('the heights are the plan\'s, with soft ends; without them the line is flat', () => {
  const y = heightOf([[1, 0], [4.4, 1], [8.2, 1], [11.5, 0]]);
  assert.deepEqual([0, 1, 4.4, 6, 8.2, 11.5, 12.6].map(y), [0, 0, 1, 1, 1, 0, 0]);
  let last = 0;
  for (let at = 1; at <= 4.4; at += 0.05) { assert.ok(y(at) >= last - 1e-9); last = y(at); }
  assert.deepEqual([0, 3, 9].map(heightOf([])), [0, 0, 0]);
  const { v, all } = laid(STAGES.noplan.model, ROOMS[0]);
  assert.equal(v.y(1), v.y(6.2));
  assert.ok(all.stops.every(({ stop }) => stop.state === 'done'));
  assert.equal(all.sectors.length, 0);
});

for (const [name, stage] of Object.entries(STAGES)) {
  test(`risk 11: ${name}: no stop, word, list or aircraft stands in the faded ends, at every size`, () => {
    for (const size of ROOMS) {
      const { v, all } = laid(stage.model, size, hanging(stage.steps)), fade = size.width < 600 ? 32 : 64, where = `${size.width} px`;
      const left = v.fadesIn ? fade : 0, right = size.width - (v.fadesOut ? fade : 0);
      const boxes: [string, Box | null][] = [['the aircraft', all.aircraft], ...all.stops.map((s): [string, Box | null] => [s.stop.id, wordsOf(s)]), ...all.stops.map((s): [string, Box | null] => [`${s.stop.id}'s mark`, { left: s.x - 5, right: s.x + 5, top: s.y, bottom: s.y }]), ...[...all.stretches.values()].map((w): [string, Box] => [w.text, { left: w.x - wide(w.text) / 2, right: w.x + wide(w.text) / 2, top: w.y, bottom: w.y }])];
      for (const [what, box] of boxes) if (box) assert.ok(box.left >= left - 0.5 && box.right <= right + 0.5 && box.top >= -0.5 && box.bottom <= size.height + 0.5, `${what} at ${where}: ${JSON.stringify(box)}, ${left} to ${right}`);
      if (all.steps) assert.ok(all.steps.left >= left && all.steps.left + all.steps.width <= right, `the steps at ${where}`);
      // The ring at the beginning is whole wherever the line begins in the picture.
      const start = v.x(stage.model.start);
      if (!v.fadesIn) assert.ok(start >= 5, `the start at ${where}: ${start}`);
    }
  });

  test(`risk 10: ${name}: the steps cover no stop's words and not the aircraft, and a sector's words cover nothing`, () => {
    for (const size of ROOMS.slice(0, 5)) {
      const h = hanging(stage.steps), { all } = laid(stage.model, size, h), stops = all.stops.map(wordsOf).filter((b) => b !== null);
      const fixed = [...stops, ...(all.aircraft ? [all.aircraft] : [])];
      if (all.steps && h) {
        const w = Math.min(h.width, all.steps.width), left = all.steps.flip ? all.steps.left + all.steps.width - w : all.steps.left, list = { left, right: left + w, top: all.steps.top, bottom: all.steps.top + h.height };
        for (const b of fixed) assert.ok(!meet(b, list), `the steps at ${size.width}`);
        fixed.push(list);
      }
      for (const { words, mark } of all.sectors) for (const b of fixed) assert.ok(!meet(b, { left: words.x, right: words.x + wide(words.text), top: words.y - 11, bottom: words.y + 4 }), `${mark.label} at ${size.width}`);
    }
  });
}

test('a sector mark beside a stop moves its words, and is left out where nothing is free', () => {
  const at = (x: number, label: string) => ({ ...STAGES.cruise.model, marks: [{ at: x, kind: 'sector' as const, label, frequency: '122.100', station: 'tower' as const }] });
  assert.equal(laid(at(9.2, 'XEXB Tower'), ROOMS[0]).all.sectors.length, 1);
  assert.equal(laid(at(9.2, 'A station with a name that is far too long for any place on this line '.repeat(3)), ROOMS[0]).all.sectors.length, 0);
  // Behind the aircraft none is drawn.
  assert.equal(laid(at(5, 'XEXB Tower'), ROOMS[0]).all.sectors.length, 0);
});

test('on a phone the frequency gives way before the station does', () => {
  const p = { ...STAGES.cruise.model, marks: [{ at: 10.9, kind: 'sector' as const, label: 'Example Long Approach', frequency: '122.100', station: 'approach' as const }] };
  for (const { mark, frequency, words } of laid(p, ROOMS[4]).all.sectors) assert.equal(words.text, frequency ? `${mark.label}, ${frequency}` : mark.label);
});

test('risk 10: the list goes to the left of a stop near the right edge', () => {
  const { v } = laid(STAGES.ready.model, ROOMS[1]);
  assert.equal(hang(v, 300, 0, 240).flip, false);
  const left = hang(v, v.end - 40, 0, 240);
  assert.equal(left.flip, true);
  assert.equal(left.left + left.width, v.end - 40 + 8);
  // Neither side has the room: pushed in, and never out of the picture.
  const narrow = laid(STAGES.ready.model, ROOMS[5]).v, pushed = hang(narrow, 160, 0, 900);
  assert.ok(pushed.left >= narrow.inn && pushed.left + pushed.width <= narrow.end);
});

test('the words of a warning and of time offline always stand', () => {
  for (const size of ROOMS) for (const name of ['cruise', 'away', 'offline', 'back']) {
    const p = STAGES[name].model, texts = [...laid(p, size, hanging(STAGES[name].steps)).all.stretches.values()].map((w) => w.text);
    for (const s of p.stretches) if (s.kind === 'turbulence' || s.kind === 'storms') assert.ok(texts.includes(s.kind), `${name} at ${size.width}`);
    if (name === 'away') assert.ok(texts.includes('offline'));
  }
});

test('a warning is a wave that begins and ends on the line; the line itself is not', () => {
  const { v } = laid(STAGES.cruise.model, ROOMS[0]), ys = (d: string) => [...d.matchAll(/[ML][\d.-]+ ([\d.-]+)/g)].map((m) => Number(m[1]));
  const wave = ys(track(v, 7.2, 7.9, true)), flat = ys(track(v, 7.2, 7.9));
  assert.ok(Math.max(...wave) - Math.min(...wave) > 6);
  assert.equal(new Set(flat).size, 1);
  assert.equal(wave[0], flat[0]);
  assert.equal(wave.at(-1), flat[0]);
  assert.equal(track(v, 20, 30), '');
});

test('the line in words: each look once, the sectors with who and when, and the warning', () => {
  assert.deepEqual(said(STAGES.cruise.model), ['Flown to here.', 'Then no ATC seen online.', 'ATC ahead: XEXB Approach, likely, 124.200, in 12 min.', 'ATC ahead: XEXB Tower, 122.100.', 'Turbulence ahead.']);
  assert.ok(said(STAGES.away.model).includes('Flown offline.'));
  assert.ok(said(STAGES.away.model).includes('Be back here.'));
});
