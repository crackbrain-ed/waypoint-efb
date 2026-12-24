import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const ValueGrid = await part('base/ValueGrid'), Value = await part('base/Value');
const value = (n: number) => h(Value, { wire: `x.${n}`, label: `Value ${n}`, figure: String(n), key: n });
const values = (n: number) => Array.from({ length: n }, (_, i) => value(i + 1));

test('one row with up to three small values, rows of three beside the large one from four on', () => {
  const name = (lead: boolean, n: number) => draw(h(ValueGrid, lead ? { lead: value(0) } : {}, values(n))).find('ul').className;
  assert.deepEqual([0, 3, 4, 7].map((n) => name(true, n)), ['wl-value-grid wl-value-grid--row', 'wl-value-grid wl-value-grid--row', 'wl-value-grid', 'wl-value-grid']);
  assert.equal(name(false, 6), 'wl-value-grid wl-value-grid--plain');
});

test('a list: the large value first, the row for the frequency last, and a missing value has no place', () => {
  const { place } = draw(h(ValueGrid, { lead: value(0), under: value(9) }, value(1), null, false, value(2)));
  assert.deepEqual([...place.querySelectorAll('li')].map((li) => li.querySelector<HTMLElement>('[data-v]')!.dataset.v), ['x.0', 'x.1', 'x.2', 'x.9']);
  assert.match(place.querySelector('li')!.className, /__lead$/);
  assert.match([...place.querySelectorAll('li')].at(-1)!.className, /__under$/);
});
