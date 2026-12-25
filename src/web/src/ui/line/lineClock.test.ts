import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import '../../testing/ui.ts';
import { GLIDE, makeClock, onceAFrame } from './lineClock.ts';

/** A page whose frames the test gives, one after another. */
function page({ hidden = false, still = false } = {}) {
  let frame: ((now: number) => void) | null = null, changed = () => {}, asked = 0, now = 1000;
  const is = { hidden, still };
  const clock = makeClock({ ask: (f) => { frame = f; return ++asked; }, drop: () => { frame = null; }, hidden: () => is.hidden, still: () => is.still, onHidden: (c) => { changed = c; } });
  return {
    clock, is, get asked() { return asked; }, get waits() { return frame !== null; },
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
