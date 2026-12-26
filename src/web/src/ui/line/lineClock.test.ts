import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import '../../testing/ui.ts';
import { FRAMES, GLIDE, LADDER, LATE, LONG, inStep, makeClock, makeLadder, onceAFrame } from './lineClock.ts';

/** A page whose frames the test gives, one after another. */
function page({ hidden = false, still = false, moving = false } = {}) {
  let frame: ((now: number) => void) | null = null, changed = () => {}, asked = 0, now = 1000;
  const is = { hidden, still, moving }, ladder = makeLadder();
  const clock = makeClock({ ask: (f) => { frame = f; return ++asked; }, drop: () => { frame = null; }, hidden: () => is.hidden, still: () => is.still, onHidden: (c) => { changed = c; }, moving: () => is.moving, now: () => now }, ladder);
  return {
    clock, is, ladder, pass(ms: number) { now += ms; }, get asked() { return asked; }, get waits() { return frame !== null; },
    tick(ms = 16) { now += ms; const f = frame; frame = null; f?.(now); },
    /** All the frames it asks for, up to far more than one movement has. */
    all() { for (let i = 0; i < 1000 && frame; i++) this.tick(); },
    hide(to: boolean) { is.hidden = to; changed(); },
  };
}

test('risk 2: at rest it asks for no frame, and one reading takes the frames of one glide', () => {
  const p = page(), drawn: number[] = [];
  assert.equal(p.asked, 0);
  p.clock.run((way) => drawn.push(way));
  p.all();
  assert.ok(p.asked > 20 && p.asked <= Math.ceil(GLIDE / 16) + 2, `${p.asked} frames`);
  assert.equal(p.waits, false);
  assert.equal(drawn.at(-1), 1);
  assert.equal(drawn.filter((way) => way === 1).length, 1);
  assert.ok(drawn.every((way, i) => way > (drawn[i - 1] ?? 0)));
  const before = p.asked;
  p.all();
  assert.equal(p.asked, before);
});

test('risks 2 and 4: hidden or still it draws the newest once, at once, and asks for nothing', () => {
  for (const how of [{ hidden: true }, { still: true }]) {
    const p = page(how), drawn: number[] = [];
    assert.equal(p.clock.moves(), false);
    p.clock.run((way) => drawn.push(way));
    assert.deepEqual(drawn, [1]);
    assert.equal(p.asked, 0);
  }
});

test('risk 4: hidden on the way it stands on the newest and stops; shown again nothing glides', () => {
  const p = page(), drawn: number[] = [];
  p.clock.run((way) => drawn.push(way));
  p.tick(); p.tick(100);
  assert.ok(drawn.at(-1)! < 1);
  p.hide(true);
  assert.equal(drawn.at(-1), 1);
  assert.equal(p.waits, false);
  const { asked } = p, { length } = drawn;
  p.hide(false);
  assert.deepEqual([p.asked, drawn.length], [asked, length]);
});

test('still mode turned on on the way ends it with the next frame', () => {
  const p = page(), drawn: number[] = [];
  p.clock.run((way) => drawn.push(way));
  p.tick(); p.tick(100);
  p.is.still = true;
  p.tick();
  assert.equal(drawn.at(-1), 1);
  assert.equal(p.waits, false);
});

test('two movements share the frames, and a stopped one draws no more', () => {
  const p = page(), a: number[] = [], b: number[] = [];
  const stop = p.clock.run((way) => a.push(way));
  p.clock.run((way) => b.push(way));
  assert.equal(p.asked, 1);
  p.tick(); p.tick(100);
  stop();
  const { length } = a;
  p.all();
  assert.equal(a.length, length);
  assert.equal(b.at(-1), 1);
  const alone = page();
  alone.clock.run(() => {})();
  assert.equal(alone.waits, false);
});

test('this is the only file of the new page that asks the browser for frames', () => {
  const src = new URL('../../', import.meta.url), asks: string[] = [];
  for (const dir of ['ui', 'pages', 'stage', 'wire']) {
    let files: string[] = [];
    try { files = readdirSync(new URL(`${dir}/`, src), { recursive: true }) as string[]; } catch { continue; }
    for (const file of files) if (/\.tsx?$/.test(file) && !/\.test\./.test(file) && /requestAnimationFrame|setInterval/.test(readFileSync(new URL(`${dir}/${file.replaceAll('\\', '/')}`, src), 'utf8'))) asks.push(`${dir}/${file.replaceAll('\\', '/')}`);
  }
  assert.deepEqual(asks, ['ui/line/lineClock.ts']);
});

test('a finger that moves a hundred times in a frame is drawn once, where it is last; dropped it is not drawn', () => {
  let frame: ((now: number) => void) | null = null, asked = 0;
  const once = onceAFrame({ ask: (f) => { frame = f; return ++asked; }, drop: () => { frame = null; } }), drawn: number[] = [], next = () => { const f = frame; frame = null; f?.(0); };
  for (let i = 0; i < 100; i++) once.draw(() => drawn.push(i));
  assert.deepEqual([asked, drawn], [1, []]);
  next();
  once.draw(() => drawn.push(100));
  next();
  assert.deepEqual([asked, drawn], [2, [99, 100]]);
  once.draw(() => drawn.push(101));
  once.drop();
  next();
  assert.deepEqual(drawn, [99, 100]);
});

test('on any screen it draws at most 30 times a second, and the way still ends at once when its time is over', () => {
  for (const hz of [50, 60, 75, 120, 144, 240]) {
    const p = page(), at: number[] = [];
    let now = 0;
    p.clock.run(() => at.push(now), 3000);
    while (p.waits) { now += 1000 / hz; p.tick(1000 / hz); }
    // 30 beats a second, and the end. A second that begins just after a late frame can hold the end of one beat more.
    const most = Math.max(...at.map((from) => at.filter((t) => t >= from && t < from + 999).length));
    assert.ok(at.length <= FRAMES * 3 + 1 && most <= FRAMES + 1 && at.length / 3 >= 20, `${hz} Hz: ${most} in a second, ${at.length} in all`);
    assert.ok(now < 3000 + 100);
  }
});

/** One reading a second for so long, each with a glide whose frames take as long as this says. */
function flown(p: ReturnType<typeof page>, seconds: number, ms: (second: number) => number) {
  const steps: number[] = [];
  for (let s = 0; s < seconds; s++) {
    p.clock.look();
    p.clock.run(() => {});
    let used = 0;
    for (; p.waits; used += ms(s)) p.tick(ms(s));
    p.pass(Math.max(0, 1000 - used));
    steps.push(p.ladder.step());
  }
  return steps;
}

test('risk 2: frames that stay late take one step after 5 seconds, and it stays there when they come right', () => {
  const p = page();
  let told = 0;
  p.ladder.onStep(() => { told++; });
  const down = flown(p, 7, () => LATE + 20);
  assert.deepEqual([down[LONG / 1000 - 1], down.at(-1)], [0, 1]);
  assert.deepEqual([...new Set(flown(p, 60, () => 16))], [1]);
  assert.equal(told, 1);
});

test('risk 2: frames around the limit change nothing, before a step and after it', () => {
  const p = page(), around = (s: number) => LATE + (s % 2 ? 2 : -2);
  assert.deepEqual([...new Set(flown(p, 60, around))], [0]);
  flown(p, 7, () => LATE + 20);
  assert.equal(p.ladder.step(), 1);
  assert.deepEqual([...new Set(flown(p, 60, around))], [1], 'neither back nor on');
});

test('the steps come one after another in their order, and only a reset goes back', () => {
  const p = page({ moving: true }), all = flown(p, 90, () => 100);
  assert.deepEqual([...new Set(all)], [0, 1, 2, 3, 4, 5, 6]);
  assert.deepEqual(LADDER, ['weather', 'activity', 'digits', 'camera', 'aircraft', 'sky']);
  for (let i = 1; i <= LADDER.length; i++) assert.ok(all.indexOf(i) - all.indexOf(i - 1) >= LONG / 1000 - 1, `step ${i}`);
  assert.deepEqual(LADDER.map(p.ladder.stands), LADDER.map(() => true));
  const { asked } = p;
  p.clock.look();
  assert.equal(p.asked, asked, 'with nothing left to take it does not look');
  assert.equal(p.clock.moves(), false, 'the aircraft jumps');
  p.ladder.reset();
  assert.deepEqual([p.ladder.step(), p.clock.moves()], [0, true]);
});

test('one late moment, and one long ago, are no 5 seconds', () => {
  const l = makeLadder();
  l.took(90, 0);
  l.took(90, 60_000);
  l.took(90, 62_000);
  assert.equal(l.step(), 0);
  l.took(90, 64_000);
  l.took(90, 65_000);
  assert.equal(l.step(), 1);
  l.took(NaN, 70_000);
  l.took(NaN, 80_000);
  assert.equal(l.step(), 1);
});

test('risk 1: it looks only with a reading, only while something moves, seen, and at most every other second', () => {
  for (const [how, looks] of [[{}, false], [{ moving: true, hidden: true }, false], [{ moving: true, still: true }, false], [{ moving: true }, true]] as const) {
    const p = page(how);
    p.clock.look();
    p.all();
    assert.equal(p.asked > 0, looks, JSON.stringify(how));
    assert.ok(p.asked <= 5);
    assert.equal(p.waits, false);
  }
  const p = page({ moving: true });
  for (let s = 0; s < 10; s++) { p.clock.look(); p.all(); p.pass(1000 - 80); }
  assert.ok(p.asked <= 25, `${p.asked} frames in 10 seconds`);
});

test('all that moves by a style goes in the steps of the clock, also a figure that is about to roll', () => {
  const TICK = 1000 / FRAMES, timeline = { currentTime: 1010 }, of = (startTime: number | null, iterations: number, more = {}) => ({ playState: 'running', startTime, timeline, effect: { getComputedTiming: () => ({ iterations }) }, ...more });
  const rain = of(1040, Infinity), dots = of(null, Infinity), figure = of(null, 1, { transitionProperty: 'transform' }), color = of(1041, 1, { transitionProperty: 'color' }), held = of(1042, Infinity, { playState: 'paused' }), done = of(TICK * 31, Infinity);
  (document as unknown as { getAnimations?: unknown }).getAnimations = () => [rain, dots, figure, color, held, done];
  try { inStep(); } finally { delete (document as unknown as { getAnimations?: unknown }).getAnimations; }
  assert.deepEqual([rain, dots, figure, color, held, done].map((a) => a.startTime), [TICK * 31, TICK * 30, TICK * 30, 1041, 1042, TICK * 31]);
});

test('the clock draws at the same moments, on whatever screen', () => {
  for (const hz of [60, 75, 144]) {
    const p = page(), at: number[] = [];
    let now = 1000;
    p.clock.run(() => { at.push(now); }, 400);
    for (let i = 0; i < hz; i++) { now += 1000 / hz; p.tick(1000 / hz); }
    assert.ok(at.length >= 10, `${at.length}`);
    assert.equal(new Set(at.map((t) => Math.floor((t * FRAMES) / 1000))).size, at.length, `${hz} Hz`);
  }
});

test('in the tablet, which is always still, there is neither a clock nor a ladder', () => {
  const world = globalThis as { __TABLET__?: boolean };
  world.__TABLET__ = true;
  try {
    const ladder = makeLadder(), drawn: number[] = [];
    const clock = makeClock({ ask: () => { throw new Error('asked for a frame'); }, drop: () => {}, hidden: () => false, still: () => false, moving: () => true, onHidden: () => {} }, ladder);
    clock.run((way) => drawn.push(way));
    clock.look();
    for (let t = 0; t < 9; t++) ladder.took(LATE * 3, t * 1000);
    assert.deepEqual([drawn, clock.moves(), ladder.step(), ladder.stands('weather')], [[1], false, 0, false]);
  } finally { world.__TABLET__ = false; }
});
