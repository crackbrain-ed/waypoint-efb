import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { field, FIELD, FIELDS } from '../gallery/measures.ts';
import type { FieldPoint } from './PointField.tsx';

const PointField = await part('data/PointField');
const show = (points: readonly FieldPoint[]) => draw(h(PointField, { ...FIELD, points })).place;
const all = (place: Element, what: string) => [...place.querySelectorAll(`svg.wl-chart ${what}`)], num = (on: Element, name: string) => Number(on.getAttribute(name));
const dots = (place: Element) => all(place, 'circle.wl-chart__dot').map((d) => ({ x: num(d, 'cx'), y: num(d, 'cy') }));
const words = (place: Element) => all(place, 'text').map((t) => t.textContent);

test('each point stands at its two values, and the scale holds them all', () => {
  const [none, half, full] = dots(show([field(0, 0, 0), field(1, 10, 20), field(2, 20, 40)]));
  assert.ok(Math.abs(half.x - (none.x + full.x) / 2) < 0.01 && Math.abs(half.y - (none.y + full.y) / 2) < 0.01 && none.y > full.y);
  assert.deepEqual(words(show(FIELDS)).filter((t) => t!.endsWith('kt')), ['0 kt', '10 kt', '20 kt']);
  const wide = show([field(0, 0, 0), field(1, 31, 70)]);
  assert.deepEqual([words(wide).includes('40 kt'), words(wide).includes('80 ft'), all(wide, '[data-beyond]').length], [true, true, 0]);
});

test('a point beyond the drawing is a triangle with its true values in words; one without its second value stands under it and the key says so', () => {
  const place = show([field(0, 5, 10), field(1, 52, 20), field(2, 8, 160), field(3, 44, 130), field(4, 3, 170), field(5, 6, null)]);
  assert.equal(all(place, '[data-beyond] path').length, 4);
  assert.equal(place.querySelector('div[data-beyond]')!.textContent, 'Beyond the drawing: 5 Dec, XEXB to XEXA, 3 kt across, about 170 ft off; 4 Dec, XEXB to XEXA, 44 kt across, about 130 ft off; 3 Dec, XEXB to XEXA, 8 kt across, about 160 ft off; and 1 more.');
  const under = all(place, '[data-sign="none"]');
  assert.equal(under.length, 1);
  assert.ok(num(under[0], 'cy') > dots(show([field(0, 0, 0), field(1, 6, null)]))[0].y);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].filter((k) => !k.closest('[data-beyond]')).map((k) => k.textContent), ['a landing', 'centreline not known']);
  assert.equal(place.querySelectorAll('tbody tr').length, 6, 'the table has them all');
  assert.equal(show([]).querySelector('.wl-chart__empty')!.textContent, FIELD.empty);
});
