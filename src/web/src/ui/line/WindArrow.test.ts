import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const WindArrow = await part('line/WindArrow');
const WindArrows = await part('line/WindArrow', 'WindArrows');
const arrow = (props: object) => draw(h(WindArrow, { toDeg: 90, kt: 20, ...props })).place.firstElementChild;
const heads = (kt: number) => arrow({ kt })?.querySelectorAll('.wl-wind-arrow__head').length ?? 0;

test('it has one to four heads by strength, and under 4 kt there is no arrow', () => {
  assert.deepEqual([0, 3, 3.9, 4, 14, 15, 29, 30, 49, 50, 140].map(heads), [0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4]);
  for (const props of [{ kt: NaN }, { toDeg: NaN }]) assert.equal(arrow(props), null);
});

test('it points where the wind blows to', () => {
  // Drawn to the right: a wind blowing to 90° is not turned.
  assert.deepEqual([90, 0, 180, 270].map((toDeg) => arrow({ toDeg })!.firstElementChild!.getAttribute('transform')), ['rotate(0)', 'rotate(-90)', 'rotate(90)', 'rotate(180)']);
  assert.ok(arrow({})!.querySelector('g > .wl-wind-arrow__body > .wl-wind-arrow__shaft'), 'it travels inside of its turn, so along its own direction');
});

test('gusts give a second stroke, the plan dots, an old reading its mark', () => {
  assert.ok(arrow({ gustKt: 30 })!.querySelector('.wl-wind-arrow__gust'));
  for (const gustKt of [null, undefined, 20, 5]) assert.equal(arrow({ gustKt })!.querySelector('.wl-wind-arrow__gust'), null);
  assert.equal(arrow({ plan: true })!.getAttribute('data-plan'), 'true');
  assert.equal(arrow({ old: true })!.getAttribute('data-old'), 'true');
});

test('it moves only when it is told to, says its name or is hidden, and is longer in the sky the stronger it blows', () => {
  assert.equal(arrow({})!.getAttribute('data-move'), null);
  assert.equal(arrow({ move: true })!.getAttribute('data-move'), 'on');
  assert.equal(arrow({})!.getAttribute('aria-hidden'), 'true');
  const named = arrow({ label: 'From 270°, 20 kt, plan' })!;
  assert.deepEqual([named.getAttribute('role'), named.getAttribute('aria-label'), named.getAttribute('aria-hidden')], ['img', 'From 270°, 20 kt, plan', null]);
  const wide = [8, 30, 80, 200].map((kt) => Number(arrow({ kt, sky: { x: 0, y: 0, nth: 0 } })!.getAttribute('width')));
  assert.ok(wide[0] < wide[1] && wide[1] < wide[2] && wide[2] === wide[3], wide.join());
});

test('the arrows of one sky never fade all at once, and each keeps its moment', () => {
  const css = readFileSync(new URL('../../../../../design-system/line/components/wind-arrow.css', import.meta.url), 'utf8');
  assert.match(css, /animation: wl-wind-arrow \S+ steps\(45\) calc\(var\(--wl-motion-drift\) \* -1 \* var\(--wl-wind-arrow-phase, \.35\)\) infinite var\(--wl-wind-arrow-way, running\);/);
  assert.match(css, /0% \{ opacity: 0;[^}]*\} 50% \{ opacity: 1;[^}]*\} 100% \{ opacity: 0;/);
  const moment = (nth: number, more = {}) => Number((arrow({ move: true, sky: { x: 0, y: 0, nth }, ...more }) as SVGElement).style.getPropertyValue('--wl-wind-arrow-phase'));
  for (const count of [4, 8]) {
    const phases = Array.from({ length: count }, (_, i) => moment(i));
    assert.equal(new Set(phases).size, count);
    for (let t = 0; t < 1; t += 0.01) {
      const shown = phases.map((p) => 1 - Math.abs(((p + t) % 1) * 2 - 1));
      assert.ok(Math.max(...shown) > 0.6 && shown.filter((o) => o > 0.3).length >= count / 2, `${count} arrows at ${t.toFixed(2)}: ${shown.map((o) => o.toFixed(2))}`);
    }
  }
  assert.equal(moment(3), moment(3, { kt: 44, toDeg: 200 }), 'a new reading changes nothing of it');
  assert.equal(arrow({ sky: { x: 0, y: 0, nth: 2 } })!.getAttribute('style'), null, 'without movement there is none');
});

test('no arrow over the line crosses a word: it moves up or down, and with no room it is left out', () => {
  const view = { width: 400, height: 300, inn: 0, end: 400, x: (at: number) => at * 40, y: () => 130 }, winds = [{ from: 1, to: 4, kt: -20, plan: true, old: false, label: 'Wind' }];
  const at = (taken: { left: number; right: number; top: number; bottom: number }[]) => [...draw(h('svg', null, h(WindArrows, { view, move: true, winds, taken }))).place.querySelectorAll('.wl-wind-arrow')].map((a) => Number(a.getAttribute('y')) + Number(a.getAttribute('height')) / 2);
  const [own] = at([]), word = { left: 60, right: 140, top: own - 6, bottom: own + 6 }, [moved] = at([word]);
  assert.ok(moved - 9 >= word.bottom || moved + 9 <= word.top, `${own} to ${moved}`);
  assert.deepEqual(at([{ ...word, top: -50, bottom: 130 }]), []);
});

test('the winds over the line stand clear of the words over its stops, and only over their own part', () => {
  const view = { width: 400, height: 300, inn: 0, end: 400, x: (at: number) => at * 40, y: () => 130 }, base = { plan: true, old: false, label: 'Wind at XAAAC, plan: 20 kt from behind' };
  const svg = draw(h('svg', null, h(WindArrows, { view, move: false, winds: [{ ...base, from: 1, to: 4, kt: -20 }, { ...base, from: 4, to: 9, kt: 40 }] }))).place;
  const arrows = [...svg.querySelectorAll('.wl-wind-arrow')].map((a) => ({ x: Number(a.getAttribute('x')) + Number(a.getAttribute('width')) / 2, y: Number(a.getAttribute('y')) + Number(a.getAttribute('height')) / 2, turn: a.querySelector('g')!.getAttribute('transform') }));
  assert.deepEqual(arrows.map((a) => Math.round(a.x)), [100, 260]);
  for (const a of arrows) assert.ok(a.y <= 130 - 72 && a.y >= 8);
  assert.deepEqual(arrows.map((a) => a.turn), ['rotate(0)', 'rotate(180)'], 'from behind it points ahead, on the nose back');
});
