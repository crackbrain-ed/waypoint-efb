import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part, window } from '../../testing/ui.ts';

const LineActivity = await part('line/LineActivity');
const at = { from: { x: 0, y: 40 }, to: { x: 200, y: 40 }, work: true, still: false };
let frames = 0;
Object.assign(globalThis, { requestAnimationFrame: () => ++frames });

test('risk 6: how much of the route is drawn is what it is given, and nothing changes it but a new one', async () => {
  const { find, again, place } = draw(h(LineActivity, { ...at, kind: 'route', share: 1 / 3 })), long = () => parseFloat(find('path').style.strokeDasharray);
  assert.ok(Math.abs(long() - 33.3) < 0.1);
  const before = place.innerHTML;
  await new Promise((done) => setTimeout(done, 120));
  assert.equal(place.innerHTML, before);
  again(h(LineActivity, { ...at, kind: 'route', share: 1 }));
  assert.equal(long(), 100);
  again(h(LineActivity, { ...at, kind: 'route', share: 9 }));
  assert.equal(long(), 100);
  for (const share of [0, -1, NaN, undefined]) {
    again(h(LineActivity, { ...at, kind: 'route', share }));
    assert.equal(place.querySelector('path'), null);
  }
  assert.equal(frames, 0);
});

test('risk 6: with nothing at work nothing moves, and the mark of a stop that was done stands only while it is given', () => {
  const { find, place, again } = draw(h(LineActivity, { ...at, kind: 'run' }));
  assert.equal(find('g').getAttribute('data-work'), 'on');
  assert.equal(place.querySelectorAll('.wl-line-activity__dot').length, 4);
  for (const kind of ['run', 'ask']) {
    again(h(LineActivity, { ...at, kind, work: false }));
    assert.equal(find('g').getAttribute('data-work'), 'off');
    assert.equal(find('g').childElementCount, 0);
  }
  again(h(LineActivity, { ...at, kind: 'none', work: false, doneAt: at.to }));
  assert.equal(place.querySelectorAll('.wl-line-activity__done').length, 1);
  again(h(LineActivity, { ...at, kind: 'none', work: false }));
  assert.equal(find('g').childElementCount, 0);
  assert.equal(frames, 0);
});

test('still: only the route, as far as it is done; the page\'s own switch counts too', () => {
  const still = (props: object) => draw(h(LineActivity, { ...at, doneAt: at.to, ...props })).find('g');
  assert.equal(still({ kind: 'run', still: true }).childElementCount, 0);
  assert.equal(still({ kind: 'ask', still: true }).childElementCount, 0);
  const route = still({ kind: 'route', share: 0.5, still: true });
  assert.equal(route.childElementCount, 1);
  assert.equal(route.getAttribute('data-work'), 'off');
  const root = window.document.documentElement;
  root.setAttribute('data-wl-motion', 'still');
  try { assert.equal(still({ kind: 'run', still: undefined }).childElementCount, 0); } finally { root.removeAttribute('data-wl-motion'); }
});

test('risk 6: a style of the line repeats a movement only while there is work, and not in still mode', () => {
  for (const name of ['line', 'line-activity', 'steps-under', 'stretch', 'away-mark', 'aircraft', 'sector-mark', 'line-node']) {
    const css = readFileSync(new URL(`../../../../../design-system/line/components/${name}.css`, import.meta.url), 'utf8');
    const rules = [...css.matchAll(/^\s*([^{}@\n]+)\{([^{}]*)\}/gm)].map((m) => ({ on: m[1].trim(), what: m[2] }));
    for (const { on } of rules.filter((r) => /infinite/.test(r.what))) {
      assert.match(on, /\[data-work="on"\]/, on);
      const moved = on.split(' ').at(-1)!;
      assert.ok(rules.some((r) => r.on.startsWith('[data-wl-motion="still"]') && r.on.endsWith(moved) && /animation: none/.test(r.what)), `${moved} goes on in still mode`);
    }
  }
});
