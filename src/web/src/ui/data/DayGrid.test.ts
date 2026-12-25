import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, drawingOf, part } from '../../testing/ui.ts';
import { year } from '../gallery/recorded.ts';

const DayGrid = await part('data/DayGrid');
const label = (days: number) => `${days} days flown`;
const day = (date: string, flights: number, imported: number) => ({ date, flights, imported, name: date.slice(5), held: `${flights} and ${imported}` });
const grid = (more = {}) => draw(h(DayGrid, { ...year, label, ...more }));

test('risk 1: the sentence has the count, and the table names every day that was flown', () => {
  const { place, find } = grid(), rows = [...place.querySelectorAll('tbody tr')];
  assert.equal(find('[role="img"]').getAttribute('aria-label'), `${year.days.length} days flown`);
  assert.deepEqual(rows.map((r) => [...r.children].map((c) => c.textContent)), year.days.map((d) => [d.name, d.held]));
  assert.equal(place.querySelectorAll('svg.wl-chart .wl-day-grid__day').length, 365);
});

test('a day tells by its form whether it was flown, imported, both, or more than once', () => {
  const { place } = grid({ from: '2026-01-05', to: '2026-01-11', days: [day('2026-01-05', 1, 0), day('2026-01-06', 0, 1), day('2026-01-07', 1, 1), day('2026-01-08', 2, 0), day('2026-01-09', 0, 2)] });
  const seen = [...place.querySelectorAll('svg.wl-chart > g, svg.wl-chart g')].filter((g) => g.querySelector(':scope > .wl-day-grid__day')).map((g) => { const at = g.querySelector('.wl-day-grid__day')!; return [at.hasAttribute('data-flown'), at.hasAttribute('data-imported'), !!g.querySelector('.wl-day-grid__inside'), !!g.querySelector('.wl-day-grid__more')]; });
  assert.deepEqual(seen, [[true, false, false, false], [false, true, false, false], [true, true, true, true], [true, false, false, true], [false, true, false, true], [false, false, false, false], [false, false, false, false]]);
  assert.equal(place.querySelector('title')!.textContent, '01-05: 1 and 0');
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent), Object.values(year.signs));
  // Only what is drawn is explained.
  assert.equal(grid({ days: [] }).place.querySelector('.wl-chart__key li'), null);
});

test('the same days draw nothing again', () => {
  const { place, again } = grid(), first = drawingOf(place);
  again(h(DayGrid, { ...JSON.parse(JSON.stringify(year)), label }));
  assert.equal(drawingOf(place), first);
});
