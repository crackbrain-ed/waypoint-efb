import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { act, click, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { flight, said, STAGES } from '../gallery/flight.ts';
import { PLANE } from '../gallery/plane.ts';
import type { LinePicture } from './geometry.ts';
import { makeClock } from './lineClock.ts';
import { BACK, MOVE, WIDE } from './move.ts';

// jsdom lays nothing out: the room is given here.
const room = { width: 1192, height: 384 };
for (const [name, side] of [['clientWidth', 'width'], ['clientHeight', 'height']] as const) Object.defineProperty(window.HTMLElement.prototype, name, { get: () => room[side], configurable: true });
const Line = await part('line/Line');
const stepsSize = await part('line/StepsUnder', 'stepsSize') as unknown as (steps: object) => { height: number };

function clocked({ hidden = false, still = false } = {}) {
  let frame: ((now: number) => void) | null = null, now = 0, asked = 0, changed = () => {};
  const is = { hidden, still };
  const clock = makeClock({ ask: (f) => { frame = f; return ++asked; }, drop: () => { frame = null; }, hidden: () => is.hidden, still: () => is.still, onHidden: (c) => { changed = c; } });
  const tick = (ms = 16) => act(() => { now += ms; const f = frame; frame = null; f?.(now); });
  return { clock, tick, asked: () => asked, waits: () => frame !== null, hide: (to: boolean) => act(() => { is.hidden = to; changed(); }) };
}
const line = (model: LinePicture, more: object = {}) => h(Line, { model, list: said(model), label: 'XEXA to XEXB as one line', drawing: PLANE, still: false, ...more });
const cruise = (at: number, more = {}) => flight(at, [4, 11.9, 0.75], more);
const at = (stage: string, name = 'one') => ({ flight: name, stage });
const planeAt = (place: Element) => Number(/translate\((\S+)/.exec(place.querySelector('.wl-aircraft')!.getAttribute('transform')!)![1]);

test('risks 1 and 2: a new reading glides, never past it, then the page asks for no more frames', () => {
  const c = clocked(), { place, again } = draw(line(cruise(6), { clock: c.clock })), from = planeAt(place);
  assert.equal(c.asked(), 0);
  again(line(cruise(6), { clock: c.clock }));
  assert.equal(c.asked(), 0, 'nothing changed');
  again(line(cruise(7), { clock: c.clock }));
  const still = draw(line(cruise(7), { clock: clocked({ still: true }).clock, still: true })), to = planeAt(still.place);
  assert.equal(planeAt(place), from);
  let last = from;
  for (let i = 0; i < 200 && c.waits(); i++) { c.tick(); assert.ok(planeAt(place) >= last && planeAt(place) <= to); last = planeAt(place); }
  assert.equal(planeAt(place), to);
  assert.equal(c.waits(), false);
  assert.ok(c.asked() < 80);
});

test('risk 2: from stage to stage the aircraft never passes the newest reading: two in a row, readings that go back, a jump over several, a core that falls silent', () => {
  const c = clocked(), { place, again } = draw(line(cruise(4.5), { clock: c.clock, moment: at('a') }));
  /** Still and in the same picture, so that its pixels are those of the move's end. */
  const end = (x: number) => planeAt(draw(line(cruise(x), { still: true })).place);
  let last = planeAt(place);
  for (const [x, stage, ticks] of [[6, 'b', 20], [7, 'c', 20], [7.05, 'c', 2], [6.98, 'c', 3], [5, 'd', 30], [10, 'g', 500]] as const) {
    again(line(cruise(x), { clock: c.clock, moment: at(stage) }));
    assert.equal(planeAt(place), last, `${stage} begins where the aircraft is`);
    const to = end(x), forward = to >= last;
    for (let i = 0; i < ticks && c.waits(); i++) {
      c.tick();
      const now = planeAt(place);
      assert.ok(forward ? now >= last && now <= to : now <= last && now >= to, `${now} between ${last} and ${to} in ${stage}`);
      last = now;
    }
  }
  assert.equal(last, end(10));
  assert.equal(c.waits(), false, 'then nothing runs');
});

test('risk 2: back from the runway takes the whole move also when a reading comes on the way, a correction in a stage does not', () => {
  const lasts = (second: string, more?: number, from = 7) => {
    const c = clocked(), { again } = draw(line(cruise(from), { clock: c.clock, moment: at('a') }));
    again(line(cruise(6), { clock: c.clock, moment: at(second) }));
    let ms = 0;
    for (; c.waits(); ms += 10) { if (more && ms === 300) again(line(cruise(more), { clock: c.clock, moment: at(second) })); c.tick(10); }
    return ms;
  };
  const near = (ms: number, is: number) => assert.ok(Math.abs(ms - is) <= 60, `${ms} for ${is}`);
  near(lasts('a'), BACK); near(lasts('b'), MOVE); near(lasts('b', 6.02), MOVE);
  // On the way on, a reading behind the aircraft is one.
  near(lasts('b', 4.6, 4.5), 300 + BACK);
});

test('at once: another flight in a move, from and to not placed; a page that takes the place of this one goes on, one that opens later does not', async () => {
  const c = clocked(), more = (moment: object | null) => ({ clock: c.clock, moment }), end = (x: number) => planeAt(draw(line(cruise(x), { still: true })).place);
  const { place, again } = draw(line(cruise(5), more(at('a'))));
  again(line(cruise(6), more(at('b')))); c.tick(); c.tick(100);
  again(line(cruise(7), more(at('b', 'two'))));
  assert.deepEqual([planeAt(place), c.waits()], [end(7), false]);
  again(line(cruise(6, { placed: false, dim: true }), more(null)));
  assert.deepEqual([planeAt(place), c.waits()], [end(6), false]);
  again(line(cruise(8), more(at('c', 'two'))));
  assert.deepEqual([planeAt(place), c.waits()], [end(8), false]);
  again(h('main', null, line(cruise(9), more(at('d', 'two')))));
  assert.deepEqual([planeAt(place), c.waits()], [end(8), true]);
  for (let i = 0; i < 200 && c.waits(); i++) c.tick();
  assert.equal(planeAt(place), end(9));
  again(line(cruise(7), more(at('e', 'three'))));
  assert.deepEqual([planeAt(place), c.waits()], [end(7), false]);
  again(null);
  await Promise.resolve();
  again(line(cruise(10), more(at('f', 'three'))));
  assert.deepEqual([planeAt(place), c.waits()], [end(10), false]);
});

/** On a leg, with the place beside it worked out by the line. `asked` counts how often the places are worked out. */
const onLeg = (at: number, from: number, to: number, part: 'leg' | 'whole' = 'leg', asked = { n: 0 }) => { const m = cruise(at), marks = [...m.marks]; Object.assign(marks, { filter: (f: never) => { asked.n++; return Array.prototype.filter.call(marks, f); } }); return { ...m, marks, camera: { from, to, rise: 0.75, part } } as LinePicture; };
const run = (c: ReturnType<typeof clocked>, draws = () => {}) => { let ms = 0; for (; c.waits() && ms < 5000; ms += 20) { c.tick(20); draws(); } return ms; };

test('another leg is one soft move, out to the whole flight a slower one, and the first picture of a page is where it belongs', () => {
  const c = clocked(), more = (stage: string) => ({ clock: c.clock, moment: at(stage) }), { place, again } = draw(line(onLeg(4.3, 1, 4.4), more('a'))), end = (m: LinePicture) => planeAt(draw(line(m, { still: true })).place);
  assert.deepEqual([planeAt(place), c.asked()], [end(onLeg(4.3, 1, 4.4)), 0]);
  again(line(onLeg(4.5, 4.4, 8.2), more('a')));
  const from = planeAt(place), x: number[] = [];
  const near = (ms: number, is: number) => assert.ok(Math.abs(ms - is) <= 80, `${ms} for ${is}`);
  near(run(c, () => { x.push(planeAt(place)); }), MOVE);
  const steps = x.map((at, i) => Math.abs(at - (x[i - 1] ?? from))), most = Math.max(...steps);
  assert.ok(steps[2] < most / 3 && steps.at(-1)! < most / 3, 'soft at both ends');
  assert.equal(planeAt(place), end(onLeg(4.5, 4.4, 8.2)));
  again(line(onLeg(13.9, -1.3, 14.3, 'whole'), more('b')));
  near(run(c), WIDE);
});

test('the places are worked out once for a leg and once for a reading, never on the way, and at rest no frame is asked for', () => {
  const c = clocked(), asked = { n: 0 }, more = (stage: string) => ({ clock: c.clock, moment: at(stage) }), { again } = draw(line(onLeg(4.3, 1, 4.4, 'leg', asked), more('a')));
  again(line(onLeg(4.5, 4.4, 8.2, 'leg', asked), more('b')));
  const before = asked.n;
  run(c);
  assert.equal(asked.n, before);
  again(line(onLeg(4.6, 4.4, 8.2, 'leg', asked), more('b')));
  const reading = asked.n, frames = c.asked();
  run(c);
  assert.deepEqual([asked.n, c.waits()], [reading, false]);
  assert.ok(c.asked() > frames);
});

test('on the way to another leg the old names go before the new ones come, a name that stays stays, and a reading does not begin the move again', () => {
  const c = clocked(), more = (stage: string) => ({ clock: c.clock, moment: at(stage) }), { place, again } = draw(line(onLeg(4.3, 1, 4.4), more('a')));
  const said = (name: string) => [...place.querySelectorAll('.wl-line-node__word')].filter((e) => e.textContent === name).map((e) => Number(e.getAttribute('opacity') ?? 1));
  again(line(onLeg(4.5, 4.4, 8.2), more('b')));
  c.tick(); c.tick(200);
  assert.ok(said('Take-off')[0] < 1 && said('Take-off')[0] > 0 && !said('Top of descent').some((o) => o > 0), JSON.stringify([said('Take-off'), said('Top of descent')]));
  const was = planeAt(place);
  again(line(onLeg(4.52, 4.4, 8.2), more('b')));
  assert.ok(Math.abs(planeAt(place) - was) < 0.5);
  c.tick(500);
  assert.ok(said('Top of descent')[0] > 0 && !said('Take-off').some((o) => o > 0));
  assert.ok(run(c) < 600);
  assert.equal(planeAt(place), planeAt(draw(line(onLeg(4.52, 4.4, 8.2), { still: true })).place));
});

/** On a leg with the branches of these moments, the last of them where the leg begins. */
const forked = (place: number, times: string[], more: Partial<LinePicture> = {}): LinePicture => {
  const m = cruise(place), stops = times.map((time, i) => ({ id: `around${i + 1}`, at: 4.5 + i, icon: 'go-around', label: 'Go-around', time, state: 'done' as const }));
  return { ...m, nodes: [...m.nodes, ...stops].sort((a, b) => a.at - b.at), branches: [{ at: 4.5, heights: [[5.5, 0.5], [13, 0]] }], left: { from: 4.5, to: 13, heights: m.heights, nodes: [] }, camera: { from: 4.4, to: 8.2, rise: 0.75, part: 'leg' }, ...more };
};
test('a branch grows out of the line once, when it comes: not again with a reading, another leg, a reload or in the debrief, and less motion has it at once', async () => {
  const ahead = (place: Element) => Math.max(planeAt(place), ...[...place.querySelectorAll('.wl-line__path--unknown')].flatMap((e) => [...e.getAttribute('d')!.matchAll(/[ML]([\d.-]+)/g)].map((m) => Number(m[1])))), bare = (place: Element) => place.querySelector('.wl-line__path--left')?.parentElement!.getAttribute('opacity') ?? null;
  const c = clocked(), more = (stage: string) => ({ clock: c.clock, moment: at(stage) }), { place, again } = draw(line(forked(4.6, [], { left: null }), more('a'))), whole = ahead(place), one = ['10:42Z'], full = (what: string) => assert.deepEqual([ahead(place), bare(place)], [whole, null], what);
  again(line(forked(4.9, one), more('b')));
  assert.ok(ahead(place) < planeAt(place) + 1 && Number(bare(place)) === 0);
  let last = 0;
  c.tick();
  for (let i = 0; i < 10; i++) { c.tick(50); assert.ok(ahead(place) >= last && ahead(place) < whole); last = ahead(place); }
  // A reading on the way goes on with it.
  again(line(forked(4.92, one), more('b')));
  assert.ok(Math.abs(ahead(place) - last) < 3, `${ahead(place)} after ${last}`);
  // Another leg on the way too.
  again(line(forked(4.94, one), more('c')));
  assert.ok(ahead(place) >= last - 3 && ahead(place) < whole);
  assert.ok(run(c) <= MOVE + 80);
  full('grown');
  const asked = c.asked();
  again(line(forked(4.94, one), more('c')));
  assert.equal(c.asked(), asked, 'at rest it asks for no frame');
  for (const [name, model, stage] of [['a reading', forked(5.4, one), 'c'], ['another stage', forked(5.6, one), 'd'], ['told no more for a moment', forked(5.62, []), 'e'], ['told again', forked(5.64, one), 'e']] as const) { again(line(model, more(stage))); full(name); run(c); full(name); }
  // The page that takes its place knows of it.
  again(h('main', null, line(forked(5.7, one), more('f')))); full('another page');
  again(h('main', null, line(forked(5.8, [...one, '10:55Z']), more('g')))); c.tick(); c.tick(200);
  assert.ok(ahead(place) < whole, 'the next branch grows too');
  assert.equal(bare(place), null, 'the plan that stands stays');
  run(c);
  again(h('main', null, line(forked(5.8, [...one, '10:55Z', '10:56Z']), more('g')))); c.tick(); c.tick(200);
  assert.ok(ahead(place) < whole, 'one that comes within a stage grows too');
  run(c);
  again(h('main', null, line(forked(13.9, [...one, '10:55Z', '10:56Z', '10:58Z'], { camera: { from: -1.3, to: 14.3, rise: 1, part: 'whole' } }), more('h')))); c.tick(); c.tick(200);
  assert.equal(bare(place), null, 'nothing grows in the whole flight');
  again(line(forked(4.9, ['11:02Z']), { ...more('i'), clock: clocked({ still: true }).clock, still: true })); full('less motion');
  // One that opens later has it whole.
  again(null);
  await Promise.resolve();
  again(line(forked(4.9, ['11:09Z']), more('j'))); full('opened later');
  assert.equal(c.waits(), false);
});

test('what stays of the plan is cut at the aircraft, at rest and on the way to another leg', () => {
  const c = clocked(), m = forked(6, ['10:42Z'], { branches: [] }), low = (camera: LinePicture['camera']) => line({ ...m, left: { from: 4.5, to: 13, heights: m.heights, nodes: [] }, camera }, { clock: c.clock, moment: at(String(camera.to)) }), { place, again } = draw(low(m.camera));
  const gap = (what: string) => {
    const x = planeAt(place), xs = [...place.querySelectorAll('.wl-line__path--left')].flatMap((e) => [...e.getAttribute('d')!.matchAll(/[ML]([\d.-]+)/g)].map((p) => Number(p[1])));
    assert.ok(xs.some((at) => at < x) && xs.some((at) => at > x) && !xs.some((at) => Math.abs(at - x) < 25), `${what}: ${xs.filter((at) => Math.abs(at - x) < 40)} at ${x}`);
  };
  gap('at rest');
  again(low({ ...m.camera, to: 12.5 }));
  for (let i = 0; i < 8; i++) { c.tick(60); gap(`after ${i}`); }
});

test('a plan that goes nowhere fades out, and without its landing there is nothing of it', () => {
  const paths = (nodes: LinePicture['nodes']) => { const m = forked(5.2, ['10:42Z']); return [...draw(line({ ...m, left: { from: 4.5, to: 7.5, fades: true, heights: [[4.5, 1], [6.4, 0], [13, 0]], nodes } })).place.querySelectorAll('.wl-line__path--left')].map((e) => Number(e.getAttribute('stroke-opacity') ?? 1)); };
  const shares = paths([{ id: 'left-ld', at: 6.4, icon: 'landing', label: 'Landing', state: 'ahead' }]);
  assert.ok(shares.length > 3 && shares[0] === 1 && shares.at(-1)! < 0.1 && shares.every((x, i) => !i || x < shares[i - 1]), `${shares}`);
  assert.deepEqual(paths([]), []);
});

test('the stop behind fills on the way, and there is one of each at the end', () => {
  const c = clocked(), { place, again } = draw(line(cruise(5.4), { clock: c.clock, moment: at('a') })), stop = (state: string) => { const m = cruise(5.4); return { ...m, aircraft: { ...m.aircraft, at: state === 'at' ? 5.4 : 6.4 }, nodes: m.nodes.map((n) => (n.id === 'toc' ? { ...n, state } : n)) } as LinePicture; };
  const seen = () => [...place.querySelectorAll('.wl-line-node')].filter((e) => e.querySelector('text')!.textContent === 'Top of climb').map((e) => [e.getAttribute('data-state'), Number(e.getAttribute('opacity') ?? 1)]);
  again(line(stop('at'), { clock: c.clock, moment: at('a') }));
  again(line(stop('done'), { clock: c.clock, moment: at('b') }));
  c.tick(); c.tick(300);
  assert.deepEqual(seen(), [['at', 1]]);
  c.tick(200);
  const [was, now] = seen();
  assert.ok(Number(was[1]) < 1 && Number(now[1]) > 0 && Math.abs(Number(was[1]) + Number(now[1]) - 1) < 0.001);
  c.tick(200);
  assert.deepEqual(seen(), [['done', 1]]);
});

test('a second stage on the way keeps the look a stop had before the first, for as long as it is seen', () => {
  const c = clocked(), { place, again } = draw(line(cruise(5.4), { clock: c.clock, moment: at('a') })), stop = (state: string, x: number) => { const m = cruise(5.4); return { ...m, aircraft: { ...m.aircraft, at: x }, nodes: m.nodes.map((n) => (n.id === 'toc' ? { ...n, state } : n)) } as LinePicture; };
  const seen = () => [...place.querySelectorAll('.wl-line-node')].filter((e) => e.querySelector('text')!.textContent === 'Top of climb').map((e) => [e.getAttribute('data-state'), Number(e.getAttribute('opacity') ?? 1)]);
  again(line(stop('ahead', 5.4), { clock: c.clock, moment: at('a') }));
  again(line(stop('at', 6), { clock: c.clock, moment: at('b') }));
  c.tick(); c.tick(200);
  again(line(stop('done', 6.4), { clock: c.clock, moment: at('c') }));
  assert.deepEqual(seen(), [['ahead', 1]]);
});

test('another window or a page without a stage ends the move: all stands at once where it goes', () => {
  const wide = room.width;
  for (const other of ['window', 'stage']) {
    const c = clocked(), { place, again } = draw(line(cruise(4.5), { clock: c.clock, moment: at('a') }));
    again(line(cruise(6), { clock: c.clock, moment: at('b') }));
    c.tick(); c.tick(200);
    if (other === 'window') room.width = wide - 100;
    const end = planeAt(draw(line(cruise(6), { still: true })).place);
    assert.ok(Math.abs(planeAt(place) - end) > 1, other);
    again(line(cruise(6), { clock: c.clock, moment: other === 'stage' ? null : at('b') }));
    assert.deepEqual([planeAt(place), c.waits()], [end, false], other);
    room.width = wide;
  }
});

test('risk 1: a reading that can\'t be placed stops the glide: the aircraft stands, and dim', () => {
  const c = clocked(), { place, again, find } = draw(line(cruise(6), { clock: c.clock }));
  again(line(cruise(7), { clock: c.clock }));
  c.tick(); c.tick(100);
  again(line(cruise(7, { dim: true }), { clock: c.clock }));
  assert.equal(c.waits(), false);
  assert.equal(find('.wl-aircraft').getAttribute('data-dim'), 'true');
  const stands = planeAt(place);
  c.tick(500);
  assert.equal(planeAt(place), stands);
});

test('risk 4: still or hidden, a new reading is drawn at once with its new values, without a frame', () => {
  const at7 = planeAt(draw(line(cruise(7), { still: true })).place);
  for (const how of [{ still: true }, { hidden: true }]) {
    const c = clocked(how), more = { clock: c.clock, still: !!how.still }, { place, again } = draw(line(cruise(6), more));
    let changes = 0;
    const seen = new window.MutationObserver(() => {});
    seen.observe(place.querySelector('.wl-aircraft')!, { attributes: true, attributeFilter: ['transform'] });
    again(line(cruise(7), more));
    changes = seen.takeRecords().length;
    assert.equal(planeAt(place), at7);
    assert.equal(changes, 1);
    assert.equal(c.asked(), 0);
  }
});

test('risk 4: hidden on the way it stands on the newest, and shown again it does not glide there', () => {
  const c = clocked(), { place, again } = draw(line(cruise(6), { clock: c.clock }));
  again(line(cruise(7), { clock: c.clock }));
  c.tick(); c.tick(100);
  c.hide(true);
  const at7 = planeAt(place);
  assert.equal(at7, planeAt(draw(line(cruise(7), { still: true })).place));
  again(line(cruise(8), { clock: c.clock }));
  const at8 = planeAt(place), { length } = [c.asked()];
  assert.ok(at8 > at7);
  c.hide(false);
  assert.equal(planeAt(place), at8);
  assert.equal(length, 1);
  assert.equal(c.waits(), false);
});

for (const [name, stage] of Object.entries(STAGES)) {
  test(`risk 5: ${name}: still, the same words, stops and marks as with movement`, () => {
    const facts = (still: boolean) => { const { place } = draw(line(stage.model, { ...stage, still })); return { words: [...place.querySelectorAll('text, p, li, button')].map((e) => `${e.textContent} ${e.getAttribute('aria-label') ?? ''}`), marks: [...place.querySelectorAll('[data-state], .wl-line__path, .wl-line__start, .wl-stretch__path, .wl-sector-mark, .wl-away-mark, .wl-aircraft, .wl-line-activity__route')].map((e) => [e.getAttribute('class'), e.getAttribute('data-state'), e.getAttribute('d')].join()) }; };
    assert.deepEqual(facts(true), facts(false));
  });
}

test('risk 7: a part flown offline has its word; one without ATC has its dots and no word, and one that is not known has neither', () => {
  const words = (name: string) => draw(line(STAGES[name].model)).find('svg').textContent!, { place, find } = draw(line(STAGES.cruise.model));
  assert.ok(place.querySelector('.wl-line__path--none') && place.querySelector('.wl-line__path--ahead'));
  assert.doesNotMatch(find('svg').textContent!, /No ATC/);
  assert.match(words('away'), /offline/);
  assert.doesNotMatch(words('offline'), /No ATC/);
});

test('the line has no words of its own: every text and every label is one it was given', () => {
  const p = STAGES.back.model, given = (text: string) => `«${text}»`, all = <T extends object>(words: T) => Object.fromEntries(Object.keys(words).map((k) => [k, given(k)])) as T;
  const model = { ...p, words: { states: all(p.words.states), stretches: all(p.words.stretches), likely: given('likely') }, nodes: p.nodes.map((n) => ({ ...n, label: given(n.id), note: given('note'), press: { id: n.id, run() {} } })), marks: p.marks.map((m) => ({ ...m, label: given('mark'), frequency: given('frequency') })) };
  const own = STAGES.back.steps!, steps = { ...own, before: given('before'), after: given('after'), words: { states: all(own.words.states), turn: given('turn'), all: given('all') }, steps: (['done', 'work', 'turn', 'failed', 'stopped', 'toCome'] as const).map((state) => ({ name: given('step'), state })) };
  const { place } = draw(line(model, { steps, label: given('label'), list: [given('list')] }));
  const texts = [...place.querySelectorAll('text, p, li')].map((e) => e.textContent!).concat([...place.querySelectorAll('[aria-label]')].map((e) => e.getAttribute('aria-label')!));
  assert.ok(texts.length > 20);
  for (const text of texts) assert.equal(text.replace(/«[^»]*»/g, '').replace(/[, ]/g, ''), '', text);
});

test('a warning and its word are drawn over the weather, the wind and the stars behind the line', async () => {
  const [Conditions, WindArrow, SunMark] = await Promise.all([part('weather/Conditions'), part('line/WindArrow'), part('weather/SunMark')]);
  const children = () => [
    h(SunMark, { key: 1, width: 1192, height: 384, stars: 1, kind: 'sunset', time: 'Sunset 10:21Z', at: { x: 600, y: 200 } }), h(WindArrow, { key: 2, toDeg: 90, kt: 40, sky: { x: 600, y: 40, nth: 0 } }),
    h(Conditions, { key: 3, fog: 'fog', storm: true, clouds: [{ cover: 'overcast', baseFt: 200 }], precip: { kind: 'rain', strength: 'heavy' }, at: { x: 600, y: 300 } }),
  ];
  const { place, find } = draw(line(STAGES.cruise.model, { children })), all = [...place.querySelectorAll('*')];
  const behind = Math.max(...[...place.querySelectorAll('.wl-conditions *, .wl-wind-arrow *, .wl-sun-mark__stars *')].map((e) => all.indexOf(e)));
  assert.ok(behind > 100, 'all of it is drawn');
  assert.ok(all.indexOf(find('.wl-stretch__path')) > behind);
  const words = [...place.querySelectorAll('.wl-stretch text')];
  assert.ok(words.length > 0 && words.every((w) => all.indexOf(w) > behind));
});

test('a warning is drawn over every other part of the line and over the sector marks', () => {
  const { place } = draw(line(STAGES.cruise.model)), all = [...place.querySelectorAll('.wl-line > *')], last = (selector: string) => all.findLastIndex((e) => e.matches(selector));
  const wave = last('.wl-stretch[data-kind="turbulence"]');
  assert.ok(wave > last('.wl-line__path') && wave > last('.wl-sector-mark') && last('.wl-sector-mark') > 0);
});

test('on a phone the warning and the part flown offline reach past the aircraft that would hide them', () => {
  room.width = 390;
  try {
    const xs = (e: Element) => [...e.getAttribute('d')!.matchAll(/[ML]([\d.-]+)/g)].map((m) => Number(m[1]));
    for (const name of ['back', 'away', 'cruise']) {
      const { place, find } = draw(line(STAGES[name].model, { steps: STAGES[name].steps })), at = planeAt(place), plane = 46 / 2;
      assert.ok(Math.max(...xs(find('.wl-stretch__path'))) >= at + plane + 7, `the wave in ${name}`);
      if (name !== 'cruise') assert.ok(Math.min(...xs(find('.wl-line__path--away'))) <= at - plane - 7, `offline in ${name}`);
    }
  } finally { room.width = 1192; }
});

test('the route stays when another action is at work, dimmed once it is whole, and goes when it is not given', () => {
  const route = (name: string) => draw(line(STAGES[name].model, STAGES[name])).place.querySelector('.wl-line-activity__route')?.getAttribute('data-whole');
  assert.deepEqual(['book', 'plan', 'file', 'sent', 'start', 'failed', 'conn', 'cruise'].map(route), [undefined, 'false', 'true', 'true', 'true', 'true', 'true', undefined]);
  assert.match(readFileSync(new URL('../../../../../design-system/line/components/line-activity.css', import.meta.url), 'utf8'), /__route\[data-whole="true"\] \{ opacity: \.45; \}/);
});

test('a stop with a press is a button with its words, the others stand in a list, and the line has one name', () => {
  let pressed = 0;
  const model = cruise(6), nodes = model.nodes.map((n) => (n.id === 'tod' ? { ...n, press: { id: 'stop.tod', run: () => { pressed++; } } } : n)), { find, place } = draw(line({ ...model, nodes }));
  const button = find('button[data-press="stop.tod"]');
  assert.equal(button.getAttribute('aria-label'), 'Top of descent, 10:28Z, to come');
  click(button);
  assert.equal(pressed, 1);
  assert.equal(place.querySelectorAll('button').length, 1);
  const said = [...place.querySelectorAll('.wl-said li')].map((li) => li.textContent);
  assert.ok(said.includes('Landing, 10:39Z, to come') && !said.some((s) => s!.startsWith('Top of descent')));
  assert.equal(find('svg').getAttribute('role'), 'img');
  assert.equal(find('svg').getAttribute('aria-label'), 'XEXA to XEXB as one line');
});

test('what it is not given it does not draw; without a room it draws nothing and still says its words', () => {
  const { place, find } = draw(line({ ...cruise(6), nodes: [], stretches: [], marks: [], heights: [] }));
  assert.equal(place.querySelectorAll('.wl-line-node, .wl-line__path, .wl-sector-mark, .wl-away-mark, .wl-steps-under, .wl-line-activity').length, 0);
  assert.ok(find('.wl-aircraft'));
  room.width = 0;
  try {
    const none = draw(line(cruise(6)));
    assert.equal(none.place.querySelector('svg'), null);
    assert.ok(none.place.querySelectorAll('.wl-said li').length > 3);
  } finally { room.width = 1192; }
});

test('what else stands on the line gets its places, under everything', () => {
  const { find } = draw(line(cruise(6), { children: (view: { x(at: number): number }) => h('circle', { id: 'light', cx: view.x(6) }) }));
  assert.equal(find('.wl-line').firstElementChild!.id, 'light');
  assert.ok(Number(find('#light').getAttribute('cx')) > 0);
});

test('what is drawn under the line is told where the steps stand, and nothing without steps', () => {
  for (const name of ['book', 'done']) {
    const { model, steps } = STAGES[name];
    let at: { left: number; right: number; top: number } | null | undefined;
    const { find, again } = draw(line(model, { steps, children: (_: unknown, place: typeof at) => { at = place; return null; } })), drawn = find('.wl-line__steps').style;
    assert.ok(Math.abs(at!.top - parseFloat(drawn.top)) < 0.01, name);
    if (drawn.left) assert.ok(Math.abs(at!.left - parseFloat(drawn.left)) < 0.01, name); else assert.ok(Math.abs(at!.right - (room.width - parseFloat(drawn.right))) < 0.01, name);
    assert.ok(at!.right > at!.left && at!.left >= 0 && at!.right <= room.width, name);
    again(line(model, { children: (_: unknown, place: typeof at) => { at = place; return null; } }));
    assert.equal(at, null);
  }
});

test('E3.9: a stretch whose ATC changes with the feed is marked new once; none is when the line is first drawn or when nothing changed', () => {
  const at = (kinds: ('aheadAtc' | 'aheadNoAtc' | 'aheadUnknown')[], now = 6) => { const m = cruise(now); return { ...m, stretches: kinds.map((kind, i) => { const to = 12 - 2 * (kinds.length - 1 - i); return { from: i ? to - 2 : now, to, kind, label: null }; }) }; };
  const { place, again } = draw(line(at(['aheadAtc', 'aheadNoAtc', 'aheadAtc']), { still: true })), fresh = () => [...place.querySelectorAll('.wl-line__path[data-new]')];
  assert.equal(fresh().length, 0);
  again(line(at(['aheadAtc', 'aheadNoAtc', 'aheadAtc'], 6.5), { still: true }));
  assert.equal(fresh().length, 0);
  again(line(at(['aheadAtc', 'aheadAtc', 'aheadAtc'], 6.5), { still: true }));
  const [one] = fresh();
  assert.deepEqual([fresh().length, one.classList.contains('wl-line__path--ahead')], [1, true]);
  // The next reading leaves it as it is, so it does not fade again; the first stretch goes when it is flown, and the others are the same.
  again(line(at(['aheadAtc', 'aheadAtc'], 8), { still: true }));
  assert.equal(fresh()[0], one);
});

test('E3.9: where one station splits a stretch only what has changed fades, and what stood there stays', () => {
  const at = (...ends: [number, 'aheadAtc' | 'aheadNoAtc'][]) => { let from = 6; return { ...cruise(6), stretches: ends.map(([to, kind]) => { const s = { from, to, kind, label: null }; from = to; return s; }) }; };
  const c = { still: true }, { place, again } = draw(line(at([12, 'aheadNoAtc']), c)), of = (what: string) => [...place.querySelectorAll(`.wl-line__path${what}`)];
  again(line(at([8, 'aheadNoAtc'], [9, 'aheadAtc'], [12, 'aheadNoAtc']), c));
  assert.deepEqual([of('[data-new]').length, of('--ahead[data-new]').length, of('--none').length], [1, 1, 2]);
  const [one] = of('[data-new]');
  // The next reading has the ends a little elsewhere.
  again(line(at([8.1, 'aheadNoAtc'], [9.1, 'aheadAtc'], [12, 'aheadNoAtc']), c));
  assert.deepEqual(of('[data-new]'), [one]);
  // It goes offline: only its part of the dotted line is new.
  again(line(at([12, 'aheadNoAtc']), c));
  assert.deepEqual([of('--ahead').length, of('--none').length, of('--none[data-new]').length], [0, 3, 1]);
});

test('E3.9: a new part that a later station cuts in two keeps its first half, and no two parts have one key', () => {
  const at = (...ends: [number, 'aheadAtc' | 'aheadNoAtc'][]) => { let from = 6; return { ...cruise(6), stretches: ends.map(([to, kind]) => { const s = { from, to, kind, label: null }; from = to; return s; }) }; };
  const said: unknown[] = [], was = console.error;
  console.error = (...a) => { said.push(a); };
  try {
    const c = { still: true }, { place, again } = draw(line(at([12, 'aheadAtc']), c));
    again(line(at([12, 'aheadNoAtc']), c));
    const [first] = place.querySelectorAll('[data-new]');
    again(line(at([8, 'aheadNoAtc'], [9, 'aheadAtc'], [12, 'aheadNoAtc']), c));
    assert.equal(place.querySelectorAll('[data-new]').length, 3);
    assert.equal(place.querySelector('[data-new]'), first);
    again(line(at([12, 'aheadAtc']), c));
    assert.equal(place.querySelectorAll('.wl-line__path--none').length, 0, 'nothing of it is left over');
  } finally { console.error = was; }
  assert.deepEqual(said, []);
});

test('a room that changes without the line being drawn anew is measured, and one that has left is let go', () => {
  const seen = new Set<Element>();
  let tell = () => {};
  class Observer {
    constructor(changed: () => void) { tell = changed; }
    observe(place: Element) { seen.add(place); }
    disconnect() { seen.clear(); }
  }
  Object.assign(globalThis, { ResizeObserver: Observer });
  try {
    const { find, again } = draw(line(cruise(6), { still: true })), top = () => Number(/, ?(\S+?)\)|\s(\S+?)\)/.exec(find('.wl-aircraft').getAttribute('transform')!)!.slice(1).find(Boolean)), before = top();
    assert.equal(seen.size, 1);
    room.height = 300;
    act(() => tell());
    assert.ok(top() < before, 'the line stays over a foot that has grown');
    again(null);
    assert.equal(seen.size, 0);
  } finally { room.height = 384; Reflect.deleteProperty(globalThis, 'ResizeObserver'); }
});

test('the line asks for the room its small steps need, the same however high the window is, and for none without steps', () => {
  try {
    for (const name of Object.keys(STAGES).filter((n) => STAGES[n].steps)) {
      const { model, steps } = STAGES[name], asked = [120, 384, 900].map((height) => { room.height = height; return parseFloat(draw(line(model, { steps })).find('.wl-line__room').style.minHeight); });
      assert.ok(asked[0] > 0 && asked.every((h) => h === asked[0]), `${name}: ${asked}`);
      room.height = asked[0];
      const { find } = draw(line(model, { steps: { ...steps!, steps: steps!.steps.map(({ press: _, ...s }) => s) } })), bare = { ...steps!, steps: steps!.steps.map(({ press: _, ...s }) => s) };
      assert.ok(parseFloat(find('.wl-line__steps').style.top) + stepsSize(bare).height <= asked[0], `${name}: the steps end under the line's room`);
    }
    room.height = 120;
    assert.equal(draw(line(STAGES.cruise.model)).find('.wl-line__room').style.minHeight, '');
  } finally { room.height = 384; }
});

const WHOLE = { from: -1.3, to: 16, rise: 1.05, part: 'whole' as const };
test('a look at the whole flight and back is each one soft move, at once in still mode, and the room of the line stays', () => {
  const c = clocked(), more = (look: object | null, still = false) => ({ clock: c.clock, moment: at('a'), look, still, steps: { ...STAGES.book.steps!, under: 'aircraft' } }), leg = onLeg(6, 4.4, 8.2), { place, again } = draw(line(leg, more(null))), was = planeAt(place), high = () => place.querySelector<HTMLElement>('.wl-line__room')!.style.minHeight, room = high();
  const near = (ms: number) => assert.ok(Math.abs(ms - MOVE) <= 80, `${ms}`);
  again(line(leg, more(WHOLE)));
  assert.equal(planeAt(place), was);
  near(run(c));
  assert.notEqual(planeAt(place), was);
  assert.ok(room);
  assert.equal(high(), room);
  again(line(leg, more(null)));
  near(run(c));
  assert.equal(planeAt(place), was);
  again(line(leg, more(WHOLE, true)));
  assert.ok(planeAt(place) !== was && !c.waits());
});

const presses = { id: 'more.stop', open: false, run: () => {} }, able = (m: LinePicture) => ({ ...m, nodes: m.nodes.map((n) => ({ ...n, press: presses })) });
test('every stop is a button or stands in the list, once, and a stop that leaves with the focus gives it to the nearest', () => {
  const c = clocked(), m = able(onLeg(6, 4.4, 8.2)), more = (look: object | null) => ({ clock: c.clock, moment: at('a'), look }), { place, again } = draw(line(m, more(WHOLE)));
  const stops = () => [...place.querySelectorAll<HTMLElement>('.wl-line__press')], heard = () => [...stops().map((b) => b.getAttribute('aria-label')!), ...[...place.querySelectorAll('.wl-line__said ul:last-child li, ul.wl-said li')].map((e) => e.textContent!)].map((s) => s.split(',')[0]).sort();
  const all = m.nodes.map((n) => n.label).sort();
  assert.deepEqual(heard(), all);
  stops()[0].focus();
  again(line(m, more(null)));
  run(c);
  assert.deepEqual(heard(), all);
  assert.ok(stops().includes(document.activeElement as HTMLElement) && stops().length < m.nodes.length);
});

test('a look has the whole flight also while a stop is at work, which else is drawn with its neighbours alone', () => {
  const at = (own: string | null) => { const { place } = draw(line({ ...onLeg(0.5, 0, 1), own }, { look: WHOLE, still: true })); return planeAt(place); };
  assert.equal(at('taxiOut'), at(null));
});

test('in the closer look a stop has its button at once where it goes to', () => {
  const c = clocked(), m = able({ ...onLeg(13.9, -1.3, 16, 'whole') }), more = (look: object | null) => ({ clock: c.clock, moment: at('a'), look }), { place, again } = draw(line(m, more(null))), left = () => place.querySelector<HTMLElement>('[data-stop="ld"]')!.style.left, was = left();
  again(line(m, more({ from: 2, to: 12.5, rise: 0.75, part: 'leg' })));
  const goes = left();
  run(c);
  assert.deepEqual([goes === was, left()], [false, goes]);
});

test('the small steps of a stop that a closer look leaves out stand under no other', () => {
  const steps = { ...STAGES.book.steps!, under: 'toc' }, m = onLeg(13.9, -1.3, 16, 'whole'), shown = (from: number, to: number) => draw(line(m, { steps, still: true, look: { from, to, rise: 0.75, part: 'leg' } })).place.querySelectorAll('.wl-line__steps').length;
  assert.deepEqual([shown(2, 12.5), shown(12.5, 15.5)], [1, 0]);
});

test('the choice of the view comes before the stops, as it is drawn', () => {
  const { place } = draw(line(able(onLeg(6, 4.4, 8.2)), { still: true, views: h('button', { className: 'example' }) }));
  assert.ok(place.querySelector('.example')!.compareDocumentPosition(place.querySelector('.wl-line__press')!) & Node.DOCUMENT_POSITION_FOLLOWING);
});
