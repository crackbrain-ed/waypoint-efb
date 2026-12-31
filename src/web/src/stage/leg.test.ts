// The part of the line in the picture: the leg the flight is on, at every width, over whole flights with everything that can go otherwise.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Snapshot } from '../state.ts';
import { storedFlight } from '../storedFlight.ts';
import { debriefViews } from '../testing/debriefViews.ts';
import { emergencyViews } from '../testing/emergencyViews.ts';
import { goes } from '../testing/goingViews.ts';
import { silence } from '../testing/missingViews.ts';
import { around, rejected, returned, stageViews } from '../testing/stageViews.ts';
import { aircraftBox, drawnOf, HIT, layoutOf, meet, pressesOf, viewOf, wholeOf, wide } from '../ui/line/geometry.ts';
import { pathOf } from './debrief/path.ts';
import { legTo, WHOLE } from './leg.ts';
import { remember, stageModel } from './model.ts';
import { pictureOf } from './picture.ts';
import type { LastPlace } from './values.ts';

Object.assign(globalThis, { __TABLET__: false });
const SIZES = [[1392, 398], [800, 700], [390, 364]] as const;
const model = (s: Snapshot, last: LastPlace | null = null) => { const m = stageModel(s, { lost: false, last }); assert.ok(m.built); return m; };
const picture = (s: Snapshot, last: LastPlace | null = null) => model(s, last).picture.model;
const seen = (p: ReturnType<typeof picture>, [width, height]: readonly [number, number], length?: number) => { const now = drawnOf(p), v = viewOf(p, now, { width, height, edge: width < 600 ? 18 : 40 }); return { v, all: layoutOf(p, now, v, null, length) }; };
const later = (s: Snapshot, minutes: number) => new Date(Date.parse(s.now) + minutes * 60000).toISOString();
const change = (s: Snapshot, how: (s: Snapshot) => void) => { how(s); return s; };
const { stages, cruise } = stageViews;
const twice = () => change(stages.rejected()[0], (s) => { s.flight!.figures.offBlocksAt = later(s, -30); rejected(s, 9, 0); }), both = () => change(goes('elsewhere', 'vatsim-approach', 6), (s) => { s.flight!.goArounds = [later(s, -8)]; });
/** Each stage and each way it can go otherwise, with the stops at both ends of its leg. */
const legs: Record<string, [() => Snapshot, string, string]> = {
  pushback: [() => stages.pushback()[0], 'off', 'to'], taxiOut: [() => stages.taxiOut()[0], 'off', 'to'], linedUp: [() => stages.linedUp()[0], 'off', 'to'], climb: [() => stages.climb()[0], 'to', 'toc'], cruise: [() => cruise.flying()[0], 'toc', 'tod'],
  descent: [() => stages.descent()[0], 'tod', 'ld'], approach: [() => stages.approach()[0], 'tod', 'ld'], taxiIn: [() => stages.taxiIn()[0], 'ld', 'on'], again: [() => stages.again()[0], 'rejected2', 'to'], returned: [() => stages.returned()[0], 'rejected1', 'stand'],
  around: [() => stages.around()[0], 'around1', 'ld'], back: [() => goes('back'), 'turn', 'ld'], elsewhere: [() => goes('elsewhere', 'vatsim-cruise'), 'turn', 'ld'], 'around, then elsewhere': [both, 'turn', 'ld'],
};

test('the next stop and the one before have their names in the picture, at every width', () => {
  for (const [name, [of, from, to]] of Object.entries(legs)) for (const size of SIZES) {
    const p = picture(of()), at = (id: string) => p.nodes.find((n) => n.id === id)!.at, { all } = seen(p, size);
    assert.deepEqual([p.camera.part, p.camera.from, p.camera.to], ['leg', at(from), at(to)], name);
    for (const id of [from, to]) assert.ok(all.stops.some((s) => s.stop.id === id && s.look !== 'dot'), `${name} at ${size[0]}: ${id}`);
  }
});

test('a warning, and a station to call soon, are in the picture also beyond the next stop', () => {
  for (const [name, how, away] of [
    ['a warning', (s: Snapshot, nm: number) => { s.flight!.warning = { ...stages.warned()[0].flight!.warning!, fromNm: nm, toNm: nm + 20 }; }, 0], ['a station', (s: Snapshot, nm: number) => {
      const { atc } = s.flight!; atc!.spans = [{ ...atc!.spans.find((x) => x.kind === 'station')!, here: false, fromNm: nm, toNm: nm + 60 }]; atc!.next = [{ ...(atc!.next[0] ?? atc!.here[0]), distanceNm: nm, minutes: 4 }];
    }, 1],
  ] as const) {
    const s = cruise.flying()[0], place = s.flight!.place!, nm = place.todNm! + 15, before = picture(s).camera.to;
    how(s, nm);
    const p = picture(s), at = away ? p.marks.find((m) => m.kind === 'sector')!.at : p.stretches.find((x) => x.kind === 'turbulence' || x.kind === 'storms')!.from;
    assert.ok(at > before && p.camera.to === 12.5, `${name} at ${at}, to ${p.camera.to}`);
    for (const size of SIZES) { const { v } = seen(p, size); assert.ok(v.x(at) > v.inn && v.x(at) < v.end, `${name} at ${size[0]}`); }
  }
});

test('fifty readings on a leg have one picture, and every name keeps its place', () => {
  for (const [of, width] of [['climb', 1392], ['climb', 390], ['approach', 800]] as const) {
    const frames = new Set<string>(), names = new Set<string>();
    let last: LastPlace | null = null, at = 0;
    for (let i = 0; i < 50; i++) {
      const s = stages[of]()[0], f = s.flight!.place!;
      s.now = s.sim.lastSampleAt = later(s, i / 10);
      Object.assign(f, of === 'climb' ? { tocMinutes: 6 - i / 10, tocNm: 40 - i / 2 } : { toGoMinutes: 6 - i / 10, toGoNm: 25 - i / 3 });
      const m = model(s, last), { v, all } = seen(m.picture.model, SIZES.find(([w]) => w === width)!);
      assert.ok(m.line.aircraft.at > at);
      [last, at] = [remember(s, m, last), m.line.aircraft.at];
      frames.add(JSON.stringify(v.frame));
      names.add(JSON.stringify(all.stops.filter((x) => x.look !== 'dot').map((x) => [x.stop.id, x.wordY - x.y, x.wordsX - x.x])));
    }
    assert.deepEqual([frames.size, names.size], [1, 1], of);
  }
});

test('not placed, without the sim or a plan, in an emergency and before Off blocks the picture has no leg', () => {
  const part = (s: Snapshot) => { const { from, to, part } = picture(s).camera; return [from, to, part]; }, lost = (s: Snapshot) => change(s, (x) => { x.flight!.place = null; });
  assert.deepEqual([part(lost(cruise.flying()[0])), part(lost(stages.climb()[0])), part(lost(stages.descent()[0]))], [[5, 12.9, undefined], [-0.2, 7, undefined], [8.7, 16.5, undefined]]);
  assert.deepEqual([part(cruise.free()[0]), part(stages.stand()[0])], [[5, 12.9, undefined], [-1.4, 3, undefined]]);
  const off = change(cruise.flying()[0], silence), last = remember(cruise.flying()[0], model(cruise.flying()[0]), null);
  Object.assign(off.sim, { state: 'off' });
  off.stage = { ...off.stage, id: 'unknown' as never };
  assert.equal(picture(off, last).camera.part, undefined);
  assert.equal(part(emergencyViews.near()[0])[2], undefined);
});

test('after a rejected take-off, and after a second one, the line goes on out of the picture and keeps its length', () => {
  for (const [s, id] of [[stages.rejected()[0], 'rejected1'], [twice(), 'rejected2']] as const) for (const size of SIZES) {
    const p = picture(s), { v, all } = seen(p, size), stop = p.nodes.find((n) => n.id === id)!;
    assert.deepEqual([p.camera.from, +(p.camera.to - stop.at).toFixed(2), v.fadesOut], [stop.at, 2.2, true], `${id} at ${size[0]}`);
    assert.ok(all.stops.some((x) => x.stop.id === id && x.look !== 'dot') && v.x(p.aircraft.at) < size[0] / 2);
    assert.ok(v.x(p.stretches.find((x) => x.kind === 'aheadUnknown')!.to) > size[0], 'dotted to the edge, not to an end');
  }
  const lined = picture(change(stages.again()[0], () => {})).camera;
  assert.equal(+(lined.to - lined.from).toFixed(2), 2.2, 'lined up again it is the same leg');
});

test('the largest and the smallest aircraft lie over no name and no step on their whole way, and never out of the room of the line', () => {
  for (const [name, [of]] of Object.entries(legs)) for (const size of SIZES) for (const length of [230, 376, 700]) {
    const p = picture(of()), { v, all } = seen(p, size, length), { from, to } = p.camera;
    // It is at On blocks only once the whole flight is in the picture.
    for (let at = p.aircraft.at; at <= (name === 'taxiIn' ? 15.1 : to); at += (to - from) / 40) {
      const plane = aircraftBox(p, v, at, length);
      assert.ok(plane.top >= -1 && plane.left >= 0 && plane.right <= size[0] && plane.bottom <= size[1], `${name} at ${size[0]}, ${length}: ${JSON.stringify(plane)}`);
      for (const s of all.stops) if (s.look !== 'dot') { const half = Math.max(wide(s.stop.label), wide(s.last)) / 2 - 2; assert.ok(!meet(plane, { left: s.wordsX - half, right: s.wordsX + half, top: s.wordY - 10, bottom: (s.last ? s.timeY : s.wordY) + 3 }), `${s.stop.label} in ${name} at ${size[0]}, ${length}, ${at.toFixed(2)}`); }
    }
    const [first, last] = [from, to].map((at) => aircraftBox(p, v, at));
    assert.ok((!v.fadesIn || first.left >= v.inn) && (!v.fadesOut || last.right <= v.end), `${name} at ${size[0]}: at both stops it is clear of the fade`);
    const hanging = { under: 'aircraft', width: 210, height: 84 }, now = drawnOf(p), view = viewOf(p, now, { width: size[0], height: size[1], edge: 18 }, hanging), { steps, aircraft } = layoutOf(p, now, view, hanging, length);
    assert.ok(steps!.top >= aircraft!.bottom, `the steps in ${name} at ${size[0]}, ${length}`);
  }
});

test('the debrief of a flight that never flew has its line from the stand on, and no leg', () => {
  const { told, debrief } = debriefViews.returned(), { camera, nodes } = pictureOf(pathOf(storedFlight(told, debrief), debrief, false), { from: 'XEXA', to: 'XEXB' }, null).model;
  assert.ok(camera.part === 'whole' && camera.from < nodes[0].at && camera.to > nodes.at(-1)!.at);
});

test('the next stop keeps its name beside a warning, wherever on the way it lies', () => {
  for (const name of ['climb', 'cruise', 'descent', 'approach']) for (const kind of ['storms', 'turbulence'] as const) for (const fromNm of [2, 10, 20, 30, 40, 50, 60]) {
    const s = legs[name][0](), next = legs[name][2];
    s.flight!.warning = { ...stages.warned()[0].flight!.warning!, kind, fromNm, toNm: fromNm + 40 };
    for (const size of SIZES) assert.notEqual(seen(picture(s), size).all.stops.find((x) => x.stop.id === next)?.look ?? 'dot', 'dot', `${next} in ${name}, ${kind} at ${fromNm} NM, ${size[0]}`);
  }
});

test('the largest aircraft is not cut at the top of a short leg', () => {
  const p = picture(legs.climb[0]()), short = { ...p, camera: { ...p.camera, from: p.camera.to - 0.8 } };
  for (const size of SIZES) assert.ok(aircraftBox(short, seen(short, size, 700).v, p.camera.to, 700).top >= 0, `${size[0]}`);
});

test('two views never follow each other within half a minute, but for a warning and the pilot\'s own word', () => {
  const down = stages.descent()[0], first = model(down), at = (seconds: number, s: Snapshot) => { s.now = s.sim.lastSampleAt = new Date(Date.parse(down.now) + seconds * 1000).toISOString(); s.flight!.id = down.flight!.id; return s; };
  const kept = { ...remember(down, first, { flight: down.flight!.id, at: 9 })!, view: { ...first.picture.model.camera, since: down.now } }, view = (s: Snapshot) => { const { from, to } = picture(s, kept).camera; return [from, to]; }, was = [9.2, 12.5];
  const again = (seconds: number) => at(seconds, change(stages.approach()[0], (s) => { around(s); s.flight!.goArounds = [at(seconds, structuredClone(s)).now]; }));
  assert.deepEqual([view(again(20)), view(again(31))[0]], [was, 11.6]);
  assert.notDeepEqual(view(at(20, goes('elsewhere', 'vatsim-descent'))), was);
  // A reading in between doesn't make it longer.
  const mid = at(20, structuredClone(down)), later31 = again(31), held = remember(mid, model(mid, kept), kept);
  assert.equal(picture(later31, held).camera.from, 11.6);
  const fly = cruise.flying()[0], leg = { ...remember(fly, model(fly), null)!, view: { from: 5.4, to: 9.2, rise: 0.75, part: 'leg' as const, since: fly.now } };
  fly.flight!.warning = { ...stages.warned()[0].flight!.warning!, fromNm: fly.flight!.place!.todNm! + 15, toNm: fly.flight!.place!.todNm! + 30 };
  assert.equal(picture(fly, leg).camera.to, 12.5);
  const roll = change(stages.taxiIn()[0], (s) => { s.flight!.ground = { part: 'rollOut', since: null, from: 'movement' }; });
  assert.deepEqual(picture(roll).camera, picture(stages.taxiIn()[0]).camera, 'the landing and the taxi are one leg');
});

test('a look at the whole flight has every stop of it, on every leg; without a leg there is none', () => {
  for (const [name, [of]] of Object.entries(legs)) {
    const p = picture(of()), all = wholeOf(p)!, last = p.nodes.at(-1)!.at, ends = Math.max(last, p.left && !p.left.fades ? p.left.nodes.at(-1)!.at : 0);
    assert.ok(all.part === 'whole' && all.from < p.start && all.to > last && all.to - ends < 3, `${name}: ${JSON.stringify(all)}`);
  }
  for (const s of [stages.stand()[0], cruise.offroute()[0], cruise.free()[0]]) assert.equal(wholeOf(picture(s)), null);
});

test('after the flight each stop has the leg that ends at it, and the first ones the way to the take-off', () => {
  const at = (id: string, n: number) => ({ id, at: n }), nodes = [at('gateOut', -1), at('off', 0), at('to', 2), at('toc', 5), at('around1', 8), at('ld', 12), at('on', 15)];
  const leg = (id: string | null, of = nodes) => { const c = legTo(of, id); return c && [c.from, c.to]; };
  assert.deepEqual(['gateOut', 'off', 'to', 'toc', 'around1', 'ld', 'on', 'gone', null].map((id) => leg(id)), [[-1, 2], [-1, 2], [0, 2], [2, 5], [5, 8], [8, 12], [12, 15], null, null]);
  // Back at the stand after a rejected take-off, and off again.
  const again = [at('standBefore', -1), at('rejected1', 2), at('gateOut', 4.4), at('off', 5.4), at('to', 7.4)];
  assert.deepEqual(['standBefore', 'rejected1', 'gateOut', 'off', 'to'].map((id) => leg(id, again)), [[-1, 2], [-1, 2], [2, 5.4], [2, 5.4], [5.4, 7.4]]);
  // Back at the stand, and the evening ends there.
  const ended = [at('off', 0), at('rejected1', 2), at('taxiIn', 3), at('stand', 4)];
  assert.deepEqual(['taxiIn', 'stand'].map((id) => leg(id, ended)), [[2, 4], [2, 4]]);
  assert.equal(leg('gateOut', nodes.slice(0, 1)), null);
});

test('nothing of the line comes under the choice of the view, wherever the aircraft is on it, in a low room too', () => {
  for (const [name, [of]] of Object.entries({ ...legs, warned: [() => stages.warned()[0]] as const, atc: [() => cruise.flying()[0]] as const })) for (const looks of [false, true]) for (const [width, height] of [...SIZES, [1304, 300], [936, 260], [360, 124], [390, 160]]) {
    const p = picture(of()), shown = looks ? { ...p, camera: wholeOf(p)! } : p, edge = width < 600 ? 18 : 40, now = drawnOf(shown), v = viewOf(shown, now, { width, height, edge, views: true }), choice = { left: edge, right: edge + 104, top: 8, bottom: 34 }, where = `${name} ${looks ? 'whole ' : ''}${width}x${height}`;
    assert.equal(layoutOf(shown, now, v, null, height < 160 ? undefined : 700).taken.filter((b) => meet(b, choice)).length, 1, `${where}: only its own room`);
    for (let i = 0; i <= 20; i++) assert.ok(!meet(aircraftBox(shown, v, p.camera.from + ((p.camera.to - p.camera.from) * i) / 20), choice), `${where}: the aircraft`);
  }
});

test('on a phone the whole flight names the stop at work, the take-off and the landing, and its first and last mark stand clear of the edge', () => {
  for (const [name, [of]] of Object.entries(legs)) {
    const p = picture(of()), shown = { ...p, camera: wholeOf(p)! }, now = drawnOf(shown), v = viewOf(shown, now, { width: 390, height: 364, edge: 18, views: true }), { stops } = layoutOf(shown, now, v);
    for (const { stop, look, x, faint } of stops) {
      assert.ok(look === 'dot' || !stop.label || /^(to|ld)$/.test(stop.id) || ['at', 'working', 'turn', 'failed'].includes(stop.state), `${name}: ${stop.id} ${stop.state}`);
      if (!faint) assert.ok(Math.abs(x - 195) < 162.01, `${name}: ${stop.id} at ${x}`);
    }
    assert.ok(stops.some((s) => /^(left-)?ld$/.test(s.stop.id) && s.look !== 'dot') && Math.abs(v.x(p.start) - 33) < 0.01, name);
  }
});

test('on a phase the aircraft is at most 150 px long, 66 on a phone, and never so small that it can not be told', () => {
  for (const [name, [of]] of Object.entries(legs)) for (const size of SIZES) {
    const { v } = seen(picture(of()), size), { left, right } = aircraftBox(picture(of()), v, 0), [least, most] = v.small ? [46, 66] : [60, 150];
    assert.ok(right - left >= least - 0.01 && right - left <= most + 0.01, `${name} ${size[0]}: ${right - left}`);
  }
});

test('the whole flight has a smaller aircraft than the phase it is looked at from, on a phone none that is larger', () => {
  for (const [name, [of]] of Object.entries(legs)) for (const size of [...SIZES, [1000, 420]] as const) {
    const p = picture(of()), camera = wholeOf(p);
    if (!camera) continue;
    const [phase, leg] = [p, { ...p, camera }].map((x) => { const { left, right } = aircraftBox(x, seen(x, size).v, 0); return right - left; });
    assert.ok(size[0] === 390 ? leg <= phase : leg < phase, `${name} ${size[0]}: ${leg} on the leg, ${phase} on the phase`);
  }
});

test('from the whole flight on the taxi in, over On blocks, to the debrief the aircraft keeps its size', () => {
  const { told, debrief } = debriefViews.done(), on = picture(stages.taxiIn()[0]), over = pictureOf(pathOf(storedFlight(told, debrief), debrief, false), { from: 'XEXA', to: 'XEXB' }, null).model;
  for (const size of SIZES) {
    const [leg, parked, after] = [{ ...on, camera: wholeOf(on)! }, { ...on, camera: WHOLE }, over].map((p) => { const { left, right } = aircraftBox(p, seen(p, size).v, 0); return right - left; });
    assert.ok(Math.abs(leg - parked) < 4 && Math.abs(parked - after) < 2, `${size[0]}: ${leg}, ${parked}, then ${after}`);
  }
});

/** The rooms a line has from the lowest window to the highest. */
const ROOMS = [[1392, 398], [1392, 180], [1000, 420], [1000, 160], [1000, 130], [800, 700], [390, 364], [390, 171], [360, 170], [360, 128]] as const;
const inRoom = (p: ReturnType<typeof picture>, [width, height]: readonly [number, number]) => { const size = { width, height, edge: width < 600 ? 18 : 40, views: true }, now = drawnOf(p), v = viewOf(p, now, size); return { size, v, all: layoutOf(p, now, v) }; };
test('the choice of the view and a stop never share a finger, and each stop is pressed at its mark', () => {
  for (const [name, [of]] of Object.entries(legs)) for (const room of ROOMS) for (const camera of [undefined, wholeOf(picture(of()))]) {
    const p = picture(of()), { size, all } = inRoom(camera ? { ...p, camera } : p, room);
    pressesOf(all.stops, size).forEach(({ x, y, up }, i) => {
      const { stop } = all.stops[i], says = `${name} ${room} ${camera ? 'leg' : 'phase'}: ${stop.id}`;
      assert.ok(x - HIT / 2 >= size.edge + 104 || y - HIT / 2 >= 56, `${says} under the choice, ${y}`);
      if (!up) assert.ok(Math.abs(y - all.stops[i].y) < HIT / 2 - 5 && Math.abs(x - all.stops[i].x) < HIT / 2, `${says} is pressed ${y - all.stops[i].y} px beside its mark`);
    });
  }
});

test('also in a low room the aircraft of the whole flight is the smaller one, at the most nine tenths where the other had to shrink', () => {
  const long = (p: ReturnType<typeof picture>, room: readonly [number, number]) => { const { v } = inRoom(p, room), { left, right } = aircraftBox(p, v, 0); return right - left; };
  let low = 0;
  for (const [name, [of]] of Object.entries(legs)) for (const room of ROOMS) {
    const p = picture(of()), camera = wholeOf(p);
    if (!camera) continue;
    const phase = long(p, room), leg = long({ ...p, camera }, room), shrunk = phase < long(p, [room[0], 700]) - 0.5;
    low += +shrunk;
    assert.ok(leg <= phase * (shrunk ? 0.9 : 1) + 0.01, `${name} ${room}: ${leg} on the leg, ${phase} on the phase`);
  }
  assert.ok(low > 0);
  const p = picture(cruise.flying()[0]), leg = long({ ...p, camera: wholeOf(p)! }, ROOMS[0]);
  assert.ok(leg > 80 && leg < 90, `${leg}`);
});
