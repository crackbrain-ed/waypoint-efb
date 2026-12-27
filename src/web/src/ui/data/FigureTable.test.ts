import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part, window } from '../../testing/ui.ts';
import { TABLE } from '../gallery/recorded.ts';

const FigureTable = await part('data/FigureTable');
/** Drawn at this width. */
function wide<T>(width: number, what: () => T): T {
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width });
  try { return what(); } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
}

test('each figure stands under the name of its column, and in little room right after that name', () => {
  const table = wide(TABLE.least, () => draw(h(FigureTable, TABLE)).place), cells = TABLE.rows.map((r) => r.cells.map((c) => [c.text, c.under ?? ''].join('')));
  assert.deepEqual([...table.querySelectorAll('th[scope="col"]')].map((c) => c.textContent), TABLE.head);
  assert.deepEqual([...table.querySelectorAll('tbody tr')].map((r) => [...r.querySelectorAll('td')].map((c) => c.textContent)), cells);
  const list = wide(TABLE.least - 1, () => draw(h(FigureTable, TABLE)).place);
  assert.equal(list.querySelectorAll('table').length, 0);
  assert.deepEqual([...list.querySelectorAll('li')].map((r) => [...r.querySelectorAll('.wl-figure-table__cell')].map((c) => c.textContent)), cells.map((row) => row.map((text, i) => `${TABLE.head[i + 1]} ${text}`)));
});

test('a row opens by its name; without a page of its own it is no button', () => {
  const asked: string[] = [], { find } = draw(h(FigureTable, { ...TABLE, opens: { press: 'example', onOpen: (id: string) => asked.push(id) } }));
  (find('[data-press="example"]') as HTMLElement).click();
  assert.deepEqual(asked, [TABLE.rows[0].id]);
  assert.equal(draw(h(FigureTable, TABLE)).place.querySelectorAll('button').length, 0);
});
