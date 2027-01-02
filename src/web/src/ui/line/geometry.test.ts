import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import type { LineModel } from '../../stage/linePlace.ts';
import { widthOf } from '../lib/letters.ts';
import { flight, STAGES, WORDS } from '../gallery/flight.ts';
import { besideAircraft, between, drawnOf, hang, heightOf, heldPitch, layoutOf, meet, stretchNow, track, viewOf, type Box, type Hanging, type LinePicture, type PlacedStop, type Size, crowds, HIT, evenly, lifted, paceOf } from './geometry.ts';
import { BACK, GLIDE, MOVE, STEADY, WIDE } from './move.ts';

/** The room of the line in the page at the five sizes, and one narrower than any phone. */
const ROOMS: Size[] = [{ width: 1192, height: 384 }, { width: 936, height: 352 }, { width: 1304, height: 398 }, { width: 712, height: 864 }, { width: 390, height: 364 }, { width: 320, height: 364 }];
const hanging = (steps: (typeof STAGES)[string]['steps']): Hanging | null => (steps ? { under: steps.under, height: steps.steps.length * 28 + (steps.before ? 28 : 0) + (steps.steps.some((s) => s.press) ? 72 : 0), width: 28 + Math.max(...steps.steps.map((s) => s.name.length)) * 8.6 } : null);
const laid = (p: LinePicture, size: Size, h: Hanging | null = null) => { const now = drawnOf(p), v = viewOf(p, now, size, h); return { now, v, all: layoutOf(p, now, v, h) }; };
const wide = (text: string) => text.length * 7.1;
const wordsOf = ({ stop, last, look, wordsX, wordY, timeY }: PlacedStop): Box | null => { const k = Math.max(wide(stop.label), wide(last)) / 2; return look === 'dot' ? null : { left: wordsX - k, right: wordsX + k, top: wordY - 12, bottom: (last ? timeY : wordY) + 5 }; };

test('the picture of the stage model fits the line: only the words are added by the page', () => {
  const taken = (m: LineModel): LinePicture => ({ ...m, words: WORDS, nodes: m.nodes.map((n) => ({ ...n, time: n.time?.at ?? null })) });
  const p = taken({ nodes: [{ id: 'to', at: 1, icon: 'takeoff', label: 'Take-off', note: null, time: { at: '10:07Z', kind: 'seen' }, state: 'done', above: false }], start: 0, heights: [], stretches: [], marks: [], aircraft: { at: 1, placed: true, pitch: 0, type: 'A320', gear: true, dim: false }, camera: { from: -1, to: 5, rise: 0.75 } });
  assert.equal(laid(p, ROOMS[0]).all.stops.length, 1);
});

test('the picture has its width with one stop on the line, with two and with none', () => {
  const [off, to] = ['off', 'to'].map((id) => STAGES.cruise.model.nodes.find((n) => n.id === id)!);
  for (const nodes of [[], [off], [off, to]]) for (const own of [null, off.id]) for (const size of ROOMS) {
    const { v, all } = laid({ ...STAGES.cruise.model, nodes, own, start: 0, heights: [], stretches: [], marks: [], aircraft: { ...STAGES.cruise.model.aircraft, at: 0.5 }, camera: { from: -1.2, to: 3.2, rise: 0.75 } }, size), where = `${nodes.length} stops, own ${own}, ${size.width} px`;
    const places = [v.x(0), v.x(1), v.ground, all.aircraft!.left, all.aircraft!.right, ...all.stops.flatMap((s) => [s.x, s.y])];
    assert.ok(places.every(Number.isFinite), `${where}: ${places}`);
    assert.ok(v.x(1) - v.x(0) > 20, `${where}: a place is ${v.x(1) - v.x(0)} px`);
    if (own && nodes.length) assert.ok(all.stops.some((s) => s.stop.id === own && s.look !== 'dot'), `${where}: its own stop has its words`);
  }
});

test('the picture stands still when a time gets other words, or goes', () => {
  for (const [name, { model }] of Object.entries(STAGES)) for (const size of ROOMS) {
    const places = [null, '10:39Z', 'plan 10:39Z', 'about 10:39Z'].map((time) => { const { v } = laid({ ...model, nodes: model.nodes.map((n) => (['off', 'to', 'toc', 'tod', 'ld', 'on'].includes(n.id) ? { ...n, note: null, time } : n)) }, size); return [v.x(0), v.x(1)]; });
    for (const one of places) assert.deepEqual(one, places[0], `${name} at ${size.width}`);
  }
});

test('a leg stands still when the time at its end gets other words, or goes, and those words end on the page\'s edge', () => {
  let held = 0;
  for (const [name, { model }] of Object.entries(STAGES)) for (const room of ROOMS) {
    const size = { ...room, edge: room.width < 600 ? 18 : 40 }, [from, to] = model.nodes.slice(-2).map((n) => n.at), where = `${name} at ${size.width}`;
    const legs = [null, '10:39Z', 'plan 10:39Z', 'about 10:39Z'].map((time) => { const { v, all } = laid({ ...model, nodes: model.nodes.map((n) => (n.at === to ? { ...n, note: null, time } : n)), camera: { ...model.camera, part: 'leg', from, to } }, size); return { places: [v.x(from), v.x(to)], end: v.ends?.right ? all.stops.find((s) => s.stop.at === to) : undefined }; });
    for (const { places, end } of legs) {
      assert.deepEqual(places, legs[0].places, where);
      if (!end || end.look === 'dot') continue;
      held++;
      assert.ok(Math.abs(end.wordsX + Math.max(widthOf(end.stop.label, 13), widthOf(end.last, 13)) / 2 - (size.width - size.edge)) < 0.6, `${where}: ${end.last}`);
    }
  }
  assert.ok(held > 100, `${held} ends`);
});

test('a last line that is wider than the room beside its mark is not cut at either end of the line', () => {
  const long = 'Exampletonianairline Crew Booking Centre', reach = widthOf(long, 13) / 2;
  let held = 0;
  for (const { model } of Object.values(STAGES)) for (const room of ROOMS) for (const one of [model.nodes[0], model.nodes.at(-1)!]) {
    const size = { ...room, edge: room.width < 600 ? 18 : 28 }, { v, all } = laid({ ...model, nodes: model.nodes.map((n) => (n === one ? { ...n, note: long, time: null, state: 'failed' as const } : n)) }, size), end = all.stops.find((s) => s.stop.id === one.id);
    if (!end || end.look === 'dot' || end.last !== long || v.fadesIn || v.fadesOut) continue;
    held++;
    assert.ok(end.wordsX - reach >= 0 && end.wordsX + reach <= size.width, `${one.id} at ${size.width}: ${end.wordsX - reach} to ${end.wordsX + reach}`);
  }
  assert.ok(held > 3, `${held} ends`);
});

test('the room kept for a time brings no further stop into the picture of a phone', () => {
  for (const width of [360, 390]) for (const at of [5, 6.2, 6.9, 7.6]) {
    const { all } = laid({ ...STAGES.cruise.model, aircraft: { ...STAGES.cruise.model.aircraft, at } }, { width, height: 364 });
    assert.deepEqual(all.stops.map((s) => s.stop.id), ['toc', 'tod', 'ld'], `${at} at ${width}`);
  }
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

test('risk 1: another stage takes the whole move also back, a correction back is short, a reading goes at one pace; not placed, and what nobody sees, is at once', () => {
  const was = drawnOf(flight(6.2, [4, 11.9, 0.75])), at = (x: number) => ({ ...was, at: x }), pace = (x: number, more = {}) => paceOf(was, at(x), { placed: true, width: 1000, ...more });
  assert.deepEqual([pace(6.2, { turned: true }), pace(5, { turned: true }), pace(6.9)], [{ ms: MOVE, soft: true }, { ms: MOVE, soft: true }, { ms: MOVE }]);
  assert.deepEqual([pace(6.1), pace(6.3), paceOf(was, { ...was, pitch: 9 }, { placed: true, width: 1000 })], [{ ms: BACK }, { ms: STEADY, even: true }, { ms: GLIDE }]);
  const leg = { ...was, from: 4, to: 8, part: 'leg' as const };
  assert.deepEqual([1.5, 2.5].map((px) => paceOf(leg, { ...leg, at: leg.at + px / 250 }, { placed: true, width: 1000 })), [null, { ms: STEADY, even: true }], 'a step of the larger aircraft that nobody sees asks for no frame');
  assert.deepEqual([true, false].map((looks) => paceOf(leg, { ...leg, from: -1, to: 16, part: 'whole' }, { placed: true, width: 1000, turned: true, looks })?.ms), [MOVE, WIDE]);
  assert.deepEqual([pace(6.9, { placed: false, turned: true }), pace(6.2001), pace(6.9, { width: 0 })], [null, null, null]);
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
  // A descent with a point on the way: no corner there, and it never climbs.
  const down = heightOf([[4.4, 1], [8.2, 1], [10.1, 0.35], [11.5, 0]]), step = 0.005, bend: number[] = [];
  for (let x = 8.2 + step; x < 11.5 - step; x += step) {
    assert.ok(down(x + step) <= down(x));
    bend.push(Math.abs(down(x + step) - 2 * down(x) + down(x - step)) / step);
  }
  assert.ok(Math.max(...bend) < 0.01, `a corner of ${Math.max(...bend)}`);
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

test('on a phone a sector keeps its frequency: beside the name, under it, or a little further from the line', () => {
  const at = (x: number, from: number, to: number) => ({ ...flight(-0.7, [from, to, 0.75]), marks: [{ at: x, kind: 'sector' as const, label: 'Example Control', frequency: '126.700', station: 'control' as const, likely: true }] });
  let two = 0;
  for (let x = 1.4; x <= 4; x += 0.2) {
    const { v, all: { sectors: [one], stops } } = laid(at(x, -1.6, 5.4), ROOMS[4]);
    assert.ok(one, `a mark at ${x}`);
    assert.equal(one.frequency, '126.700', `${x}`);
    assert.equal(one.words.text, one.two ? 'Example Control' : 'Example Control, 126.700');
    const box = { left: one.words.x, right: one.words.x + wide(one.two ? '126.700, likely' : 'Example Control, 126.700, likely'), top: one.words.y - 11, bottom: one.words.y + 4 + (one.two ? 17 : 0) };
    assert.ok(box.left >= v.inn && box.right <= v.end + 1, `inside at ${x}`);
    for (const stop of stops) { const words = wordsOf(stop); if (words) assert.ok(!meet(words, box), `${x}: ${stop.stop.label}`); }
    two += Number(!!one.two);
  }
  assert.ok(two > 0);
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

test('a warning ahead and a part flown offline are seen beside the aircraft, at every size', () => {
  const seen = (p: LinePicture, size: Size, h: Hanging | null) => {
    const { now, v, all } = laid(p, size, h);
    return p.stretches.filter((s) => s.kind === 'flownOffline' || s.kind === 'turbulence' || s.kind === 'storms').map((s) => {
      const drawn = besideAircraft(stretchNow(s, p.aircraft.at, now.at), now.at, v, all.aircraft, all.stops), from = v.x(drawn.from), to = v.x(drawn.to), plane = all.aircraft!;
      // Time offline only ever reaches away from the aircraft. A warning never lies over it, and begins at the nose where it was reached.
      if (s.kind === 'flownOffline') assert.ok(drawn.to === s.to && drawn.from <= s.from);
      else if (s.to > now.at) { assert.ok(from >= plane.right - 0.01 && drawn.to >= s.to, `${s.kind} lies over the aircraft`); assert.ok(v.x(s.from) < plane.right || drawn.from === s.from); }
      for (const n of all.stops) if (n.look !== 'words' && drawn.to > s.to && n.x > plane.right) assert.ok(to < n.x - 4, `${s.kind} runs over ${n.stop.id}`);
      return { kind: s.kind, px: Math.max(0, plane.left - from) + Math.max(0, to - plane.right), reached: drawn.from !== s.from || drawn.to !== s.to };
    });
  };
  for (const size of ROOMS.slice(0, 5)) for (const name of ['cruise', 'begins', 'away', 'soon', 'back', 'offline']) for (const s of seen(STAGES[name].model, size, hanging(STAGES[name].steps))) assert.ok(s.px >= 7, `${s.kind} in ${name} at ${size.width}: ${s.px} px`);
  // Wherever the aircraft is while the warning is ahead or around it.
  for (const size of ROOMS.slice(0, 5)) for (let at = 5; at < 7.85; at += 0.05) for (const s of seen({ ...flight(at, [4, 11.9, 0.75]), stretches: [{ from: 7.2, to: 7.9, kind: 'turbulence' }] }, size, null)) assert.ok(s.px >= 6.9, `at ${at}, ${size.width}: ${s.px} px`);
  // From the first moment offline, and to the last of a warning; one that is behind claims nothing ahead.
  const at = (from: number, to: number, kind: 'flownOffline' | 'turbulence') => seen({ ...STAGES.cruise.model, stretches: [{ from, to, kind }] }, ROOMS[4], null)[0];
  assert.ok(at(6.19, 6.2, 'flownOffline').px >= 7);
  assert.ok(at(6.1, 6.21, 'turbulence').px >= 7);
  assert.equal(at(5.9, 6.2, 'turbulence').reached, false);
  assert.equal(at(7.2, 7.9, 'turbulence').reached, false);
});

test('the word "offline" stands at its own part, and no word of a stretch touches the aircraft or the steps', () => {
  for (const size of ROOMS.slice(0, 5)) for (const [name, stage] of Object.entries(STAGES)) {
    const h = hanging(stage.steps), { v, all } = laid(stage.model, size, h), where = `${name} at ${size.width}`;
    for (const [i, w] of all.stretches) {
      const box = { left: w.x - wide(w.text) / 2, right: w.x + wide(w.text) / 2, top: w.y - 12, bottom: w.y + 5 }, s = stage.model.stretches[i];
      if (all.aircraft) assert.ok(!meet(box, { left: all.aircraft.left - 3, right: all.aircraft.right + 3, top: all.aircraft.top - 3, bottom: all.aircraft.bottom + 3 }), `"${w.text}" touches the aircraft, ${where}`);
      if (all.steps && h) { const width = Math.min(h.width, all.steps.width), left = all.steps.flip ? all.steps.left + all.steps.width - width : all.steps.left; assert.ok(!meet(box, { left: left - 3, right: left + width + 3, top: all.steps.top - 3, bottom: all.steps.top + h.height + 3 }), `"${w.text}" touches the steps, ${where}`); }
      if (s.kind !== 'flownOffline') continue;
      assert.ok(w.x > v.x(s.from) - wide(w.text) / 2 && w.x < v.x(s.to) + wide(w.text) / 2, where);
      assert.ok(Math.abs(w.y - v.y(s.from)) <= 50, `${where}: ${w.y - v.y(s.from)} px from the line`);
    }
  }
});

test('a part without a track has the words it was given, and the same dots without any say nothing', () => {
  const p = STAGES.cruise.model, said = (kind: 'aheadUnknown' | 'aheadNoAtc', label: string | null) => [...laid({ ...p, stretches: p.stretches.map((x) => (x.kind === 'aheadNoAtc' ? { ...x, kind, label } : x)) }, ROOMS[4]).all.stretches.values()].map((w) => w.text);
  assert.ok(p.stretches.some((x) => x.kind === 'aheadNoAtc'));
  assert.ok(said('aheadUnknown', 'not recorded').includes('not recorded'));
  assert.deepEqual([said('aheadUnknown', null), said('aheadNoAtc', null)].map((all) => all.filter((w) => w !== 'turbulence')), [[], []]);
});

test('the words of a warning and of time offline stand; only over the steps on a phone a warning may be its wave alone', () => {
  for (const size of ROOMS) for (const name of ['cruise', 'away', 'offline', 'back']) {
    const p = STAGES[name].model, texts = [...laid(p, size, hanging(STAGES[name].steps)).all.stretches.values()].map((w) => w.text);
    for (const s of p.stretches) if ((s.kind === 'turbulence' || s.kind === 'storms') && !(size.width < 600 && STAGES[name].steps)) assert.ok(texts.includes(s.kind === 'storms' ? 'thunderstorms' : s.kind), `${name} at ${size.width}`);
    if (name === 'away') assert.ok(texts.includes('offline'));
  }
});

test('in cruise the aircraft leaves the line around it to be seen, at every width', () => {
  const p = STAGES.cruise.model, now = drawnOf(p);
  for (const width of [360, 390, 800, 1024, 1192, 1392]) {
    const all = layoutOf(p, now, viewOf(p, now, { width, height: 424 })), long = all.aircraft!.right - all.aircraft!.left;
    const before = Math.max(...all.stops.map((s) => s.x).filter((x) => x < all.aircraft!.left)), after = Math.min(...all.stops.map((s) => s.x).filter((x) => x > all.aircraft!.right));
    assert.ok(long <= width * 0.13 && long >= 40, `${long} px of ${width}`);
    assert.ok(long <= (after - before) * 0.45, `${long} of the ${after - before} px between its stops at ${width}`);
  }
});

test('on a phone the word of a warning stands as near to its wave as the aircraft beside it lets it', () => {
  const p = { ...STAGES.cruise.model, aircraft: { ...STAGES.cruise.model.aircraft, at: 6.9 } }, now = drawnOf(p), v = viewOf(p, now, { width: 390, height: 424 });
  const i = p.stretches.findIndex((s) => s.kind === 'turbulence'), word = layoutOf(p, now, v).stretches.get(i)!, wave = v.y((p.stretches[i].from + p.stretches[i].to) / 2);
  assert.ok(Math.abs(word.y - wave) <= 40, `${word.y - wave} px`);
  assert.deepEqual(layoutOf(p, now, v).stops.filter((s) => s.look !== 'dot').map((s) => s.stop.id), ['toc', 'tod', 'ld'], 'and takes no stop its name');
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

test('before the flight the line stays where it is while steps hang from it', () => {
  for (const name of ['book', 'file']) for (const size of ROOMS) {
    const { model, steps } = STAGES[name], stop = (h: Hanging | null) => { const { v } = laid(model, { ...size, height: 106 }, h); return v.ground; };
    assert.equal(stop(hanging(steps)), stop(null), `${name} at ${size.width}`);
  }
});

test('a warning\'s wave begins at the nose: at every width, for the A320, the shortest and the longest aircraft drawn', () => {
  const folder = new URL('../../../../../design-system/wallpapers/aircraft/', import.meta.url);
  const units = (name: string) => Number(/viewBox="-?[\d.]+ -?[\d.]+ ([\d.]+) /.exec(readFileSync(new URL(name, folder), 'utf8'))![1]);
  const lengths = readdirSync(folder).filter((f) => /^[a-z0-9]+\.svg$/.test(f)).map(units).sort((a, b) => a - b), types = [units('a320.svg'), lengths[0], lengths.at(-1)!];
  assert.ok(types[1] < types[0] && types[0] < types[2]);
  for (const size of ROOMS) for (const length of types) for (let at = 5; at < 7.9; at += 0.1) for (const kind of ['turbulence', 'storms'] as const) {
    const p: LinePicture = { ...flight(at, [4, 11.9, 0.75]), stretches: [{ from: 5.4, to: 7.9, kind, label: 'turbulence' }] }, now = drawnOf(p), v = viewOf(p, now, size), all = layoutOf(p, now, v, null, length), plane = all.aircraft!;
    const drawn = besideAircraft(stretchNow(p.stretches[0], at, at), at, v, plane, all.stops), left = Math.min(...[...track(v, drawn.from, drawn.to, true).matchAll(/[ML]([\d.-]+) /g)].map((m) => Number(m[1])));
    assert.ok(left >= plane.right - 0.1, `${size.width}, ${length} long, at ${at.toFixed(1)}: ${left} is left of the nose, ${plane.right}`);
    for (const w of all.stretches.values()) assert.ok(!meet({ left: w.x - wide(w.text) / 2, right: w.x + wide(w.text) / 2, top: w.y - 12, bottom: w.y + 5 }, plane), `the word is over the aircraft at ${size.width}`);
  }
});

test('two stops closer than a finger is wide have their buttons one above the other, the lower in rank over the line', () => {
  for (const size of ROOMS) for (const stage of Object.values(STAGES)) {
    const { stops } = laid(stage.model, size).all, up = lifted(stops), tops = stops.map((s, i) => ({ x: s.x, top: up[i] ? -HIT / 2 : 0 }));
    tops.forEach((a, i) => { const b = tops[i + 1]; if (b && b.x - a.x < HIT / 2) assert.notEqual(a.top, b.top, `${stops[i].stop.id} beside ${stops[i + 1].stop.id} at ${size.width}`); });
  }
});

test('a stop makes room for a neighbour only where that one stays on the line', () => {
  const stop = (id: string, x: number): PlacedStop => ({ stop: { id, at: x, icon: 'stand', label: id, note: null, state: 'done' }, last: '', x, y: 0, look: 'full', wordsX: x, wordY: 0, timeY: 0 });
  assert.deepEqual(lifted([stop('ld', 0), stop('taxiIn', 30), stop('on', 60)]), [false, true, false]);
  assert.deepEqual(lifted([stop('gateOut', 0), stop('off', 30)]), [true, false]);
});

test('the sign of the gate stands clear of the ring around the stop at work', () => {
  let seen = 0;
  const p = { words: WORDS, ...JSON.parse(readFileSync(new URL('../../../../../design-system/line/scenes/dispatch.json', import.meta.url), 'utf8')).conn.line } as LinePicture;
  for (const width of [320, 340, 360, 375, 390, 410, 430, 712, 1192]) {
    const { stops } = laid(p, { width, height: 364, edge: width < 600 ? 18 : 28 }, { under: 'connect', height: 84, width: 180 }).all, gate = stops.find((s) => s.stop.id === 'gateOut'), work = stops.find((s) => s.stop.state === 'working')!;
    if (gate?.signX === undefined) continue;
    const ring = 24, sign: Box = { left: gate.signX, right: gate.signX + 18, top: gate.wordY - 14, bottom: gate.wordY + 4 };
    assert.ok(!meet(sign, { left: work.x - ring, right: work.x + ring, top: work.y - ring, bottom: work.y + ring }), `${width}`);
    seen++;
  }
  assert.ok(seen > 0);
});

test('buttons that lie over each other are one crowd, also through one between them, and one alone is none', () => {
  const at = (...all: [number, number][]) => crowds(all.map(([x, y]) => ({ x, y })));
  assert.deepEqual(at([10, 50], [40, 28], [70, 50], [200, 50]), [[0, 1, 2], [0, 1, 2], [0, 1, 2], []]);
  assert.deepEqual(at([10, 50], [54, 50], [60, 0]), [[], [], []], 'side by side and one above the other');
  assert.deepEqual(at([10, 50], [30, 0], [60, 50], [80, 50]), [[], [], [2, 3], [2, 3]]);
});

test('the place to be back by gives way to the small steps, and stands wherever there are none', () => {
  let gone = 0;
  for (const size of ROOMS) for (let ahead = 0.2; ahead < 3; ahead += 0.2) {
    const p: LinePicture = { ...flight(5.4, [4, 11.9, 0.75]), away: { at: 5.4 + ahead, label: 'be back here' } }, h: Hanging = { under: 'aircraft', height: 84, width: 240 };
    assert.ok(laid(p, size).all.away || laid(p, size).v.x(p.away!.at) > laid(p, size).v.end, `${size.width}, ${ahead.toFixed(1)} ahead`);
    const { all } = laid(p, size, h), { away, steps } = all;
    if (!away) { gone++; continue; }
    const right = steps!.flip ? steps!.left + steps!.width : steps!.left + Math.min(steps!.width, h.width), list: Box = { left: right - Math.min(steps!.width, h.width), right, top: steps!.top, bottom: steps!.top + h.height }, k = wide(away.words.text) / 2;
    assert.ok(!meet(list, { left: away.x - 1, right: away.x + 1, top: away.top, bottom: away.bottom }) && !meet(list, { left: away.words.x - k, right: away.words.x + k, top: away.words.y - 12, bottom: away.words.y + 5 }), `${size.width}, ${ahead.toFixed(1)} ahead`);
  }
  assert.ok(gone > 0);
});

test('on a phone the stops of a flight that has not begun have their names where there is room; Start gives way only beside a stop at work', () => {
  const at = { book: -10, plan: -8, file: -6, start: -4, connect: -2, off: 0 }, says = { book: ['Book', 'vAMSYS'], plan: ['Plan', 'SimBrief'], file: ['File', 'VATSIM'], start: ['Launch', '2 apps'], connect: ['Connect', 'vPilot'], off: ['Off blocks', '10:00Z'] };
  const p = (busy: boolean): LinePicture => ({
    words: WORDS, nodes: (Object.keys(at) as (keyof typeof at)[]).map((id) => ({ id, at: at[id], icon: 'power', label: says[id][0], note: says[id][1], state: busy && id === 'plan' ? 'working' : 'ahead' })), start: -11.4,
    heights: [], stretches: [{ from: -11.4, to: 0, kind: 'aheadUnknown' }], marks: [], aircraft: { at: -11.4, placed: true, pitch: 0, gear: true, dim: false }, camera: { from: -11.75, to: 1.4, rise: 0.5 },
  });
  const named = (busy: boolean) => laid(p(busy), { width: 354, height: 300 }).all.stops.filter((s) => s.look === 'full').map((s) => s.stop.id);
  assert.ok(named(false).includes('start') && named(false).includes('connect'), named(false).join());
  assert.ok(!named(true).includes('start'));
});

test('the ends of the line stand on the edges of the page, with the aircraft whole, and nothing that is read goes away for it', () => {
  const edges = [40, 28, 40, 28, 18, 18], seen: Record<string, string[]> = { left: [], words: [], ring: [], none: [] };
  for (const [name, { model, steps }] of Object.entries(STAGES)) for (const [i, room] of ROOMS.entries()) {
    const edge = edges[i], { v, all } = laid(model, { ...room, edge }, hanging(steps)), was = laid(model, room, hanging(steps)).all, where = `${name}, ${room.width}`, end = Math.max(...model.stretches.map((s) => s.to), ...model.nodes.map((n) => n.at));
    const plane = all.aircraft, half = ({ stop, last }: PlacedStop) => Math.max(32, widthOf(stop.label, 13), widthOf(last, 13)) / 2, [first, last] = [model.start, end].map((at) => all.stops.find((s) => s.stop.at === at));
    if (plane && was.aircraft!.left >= 0 && was.aircraft!.right <= room.width) assert.ok(plane.left >= -0.5 && plane.right <= room.width + 0.5, `${where}: the aircraft from ${plane.left} to ${plane.right}`);
    // Every stop ahead, every sector and every warning is said as it was without the edges.
    const said = (l: typeof all) => [...l.stops.filter((s) => s.look !== 'dot' && s.stop.state !== 'done').map((s) => s.stop.id), ...l.sectors.map((s) => `${s.mark.label} ${s.frequency}`), ...l.stretches.keys()];
    assert.deepEqual(said(was).filter((w) => !said(all).includes(w)), [], where);
    assert.deepEqual(was.stops.filter((s) => s.stop.state !== 'done' && !all.stops.some((n) => n.stop.id === s.stop.id)).map((s) => s.stop.id), [], `${where}: a stop that can be pressed`);
    if (!v.ends) { seen.none.push(where); continue; }
    // The aircraft at an end needs more than the edge, and moves it.
    const held = (at: number) => !!plane && Math.abs(v.x(at) - v.x(model.aircraft.at)) < 1;
    if (!v.fadesIn && v.ends.left && !held(model.start)) { seen.left.push(where); assert.ok(Math.abs(v.x(model.start) - (first && first.look !== 'dot' ? half(first) : 6) - edge) < 0.6, `${where}: the line begins at ${v.x(model.start)}`); }
    if (v.fadesOut || !v.ends.right || held(end)) continue;
    seen[v.ends.right].push(where);
    assert.ok(Math.abs(v.x(end) + (v.ends.right === 'words' && last ? half(last) : 6) - room.width + edge) < 0.6, `${where}: the line ends at ${v.x(end)}`);
  }
  assert.ok(seen.left.length > 5 && seen.words.length > 0 && seen.ring.length > 0, JSON.stringify(seen));
});

test('on the narrowest phone the words of a short stretch between two stops lie over neither of their names nor times', () => {
  const p = JSON.parse(readFileSync(new URL('../../../../../design-system/line/scenes/carried.json', import.meta.url), 'utf8')).unread.line as LinePicture;
  for (const width of [360, 390]) {
    const { all } = laid(p, { width, height: 124 }), said = [...all.stretches.values()];
    assert.ok(said.some((w) => w.text === 'SIGMETs not read') && !said.some((w) => /ATC/.test(w.text)), `${width}`);
    for (const w of said) for (const s of all.stops) {
      const words = wordsOf(s), box = { left: w.x - wide(w.text) / 2, right: w.x + wide(w.text) / 2, top: w.y - 12, bottom: w.y + 5 };
      assert.ok(!words || !meet(box, words), `"${w.text}" is over "${s.stop.label}" at ${width}`);
    }
  }
});

test('on a low phone the words of a short stretch between the aircraft and the landing stand clear of the names of the stops, or are left out', () => {
  const p = JSON.parse(readFileSync(new URL('../../../../../design-system/line/scenes/stages.json', import.meta.url), 'utf8')).warned.line as LinePicture;
  for (const width of [360, 375, 390]) for (const height of [118, 121, 124, 180]) {
    const { all } = laid(p, { width, height, edge: 18 }), words = [...all.stretches.values()]; assert.ok(height < 180 || words.some((w) => w.text === 'turbulence'), `${width}`); assert.ok(words.every((w) => w.text === 'turbulence'), `${width}x${height}`);
    for (const w of words) for (const s of all.stops) { const box = { left: w.x - wide(w.text) / 2, right: w.x + wide(w.text) / 2, top: w.y - 12, bottom: w.y + 5 }, name = wordsOf(s); assert.ok(!name || !meet(box, name), `"${w.text}" is over "${s.stop.label}" at ${width}x${height}`); }
  }
  // With more height all of them have their names but the taxi.
  const { stops } = laid(p, { width: 375, height: 150, edge: 18 }).all;
  assert.deepEqual(stops.filter(wordsOf).map((s) => s.stop.label), ['Top of descent', 'Landing']);
  assert.ok(stops.filter((s) => !wordsOf(s) && s.stop.label !== 'Taxi in').every((s) => s.stop.state === 'done'));
});

test('in a low window the room asked for by the small steps lies under the line, which stands as without them', () => {
  const { model } = STAGES.cruise, now = drawnOf(model), hanging = { under: '', width: 200, height: 100 }, ground = (size: Size, h: Hanging | null = null) => viewOf(model, now, size, h).ground;
  const alone = ground({ width: 1000, height: 124 });
  assert.equal(ground({ width: 1000, height: 202, free: 124 }, hanging), alone);
  assert.notEqual(ground({ width: 1000, height: 202 }, hanging), alone);
  // A high window has it anyway, and a phone moves all its rows for them.
  assert.equal(ground({ width: 1000, height: 424, free: 424 }, hanging), ground({ width: 1000, height: 424 }, hanging));
  assert.equal(ground({ width: 390, height: 202, free: 124 }), ground({ width: 390, height: 202 }));
});

test('stops at the same distance: the first and the last ring stand on the edges, on every width', () => {
  for (const width of [324, 354, 750]) {
    const xs = [0, 1, 2, 3, 4].map((i) => { const { share, by } = evenly(i, 5); return share * width + by; });
    assert.deepEqual([xs[0], xs[2], xs[4]], [16, width / 2, width - 16]);
    for (let i = 1; i < 5; i++) assert.ok(Math.abs(xs[i] - xs[i - 1] - (width - 32) / 4) < 1e-9 && xs[i] - xs[i - 1] > HIT);
  }
});
