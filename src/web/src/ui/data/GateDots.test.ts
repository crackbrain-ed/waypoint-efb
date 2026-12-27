import assert from 'node:assert/strict';
import { test } from 'node:test';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { GATES } from '../gallery/measures.ts';

const GateDots = await part('data/GateDots');
const words = { yes: 'stable', not: 'not yet', none: 'not recorded' }, label = (all: { id: string; stable: number; of: number }[]) => all.map((r) => `${r.id} ${r.stable} of ${r.of}`).join(', ');
const frame = { label, head: 'Flight', words, empty: 'Your first approach shows here.' };
const flights = ['1 Nov', '2 Nov', '3 Nov'].map((name, i) => ({ id: `f${i}`, name })), rows = [{ id: 'a', name: '1,000 ft', values: ['yes', 'not', 'none'] }, { id: 'b', name: '500 ft', values: ['yes', 'yes'] }];

test('risks 1 and 3: each point has its word in the table, and what is missing is told apart from not yet', () => {
  const { place, find } = draw(h(GateDots, { ...frame, flights, rows }));
  assert.equal(find('[role="img"]').getAttribute('aria-label'), 'a 1 of 2, b 2 of 2');
  assert.deepEqual([...place.querySelectorAll('tr')].map((r) => [...r.children].map((c) => c.textContent)), [['Flight', '1,000 ft', '500 ft'], ['1 Nov', 'stable', 'stable'], ['2 Nov', 'not yet', 'stable'], ['3 Nov', 'not recorded', 'not recorded']]);
  assert.deepEqual([...place.querySelectorAll('svg.wl-chart circle')].map((c) => c.getAttribute('data-sign')), ['in', 'out', 'none', 'in', 'in']);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__sign')].map((s) => s.textContent), ['stable', 'not yet', 'not recorded']);
});

test('the key names only the signs that are there, and the newest flight is marked when it is asked for', () => {
  const one = [{ id: 'a', name: '1,000 ft', values: ['yes', 'yes', 'yes'] }], { place } = draw(h(GateDots, { ...frame, flights, rows: one, newest: 'the last flight' }));
  assert.deepEqual([...place.querySelectorAll('.wl-chart__sign')].map((s) => s.textContent), ['stable', 'the last flight']);
  assert.deepEqual([...place.querySelectorAll('svg.wl-chart circle')].map((c) => c.hasAttribute('data-newest')), [false, false, true]);
});

test('no flight yet: its words', () => {
  assert.equal(draw(h(GateDots, { ...frame, flights: [], rows: rows.map((r) => ({ ...r, values: [] })) })).place.textContent, frame.empty);
});

test('a phone has ten: its name counts the same flights as its points and its table', () => {
  const many = Array.from({ length: 20 }, (_, i) => ({ id: `f${i}`, name: `${i + 1} Nov` })), values = many.map((_, i) => (i === 12 ? 'none' : i < 5 || i === 15 ? 'not' : 'yes'));
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  for (const [width, said, points] of [[800, 'a 13 of 19', 20], [390, 'a 8 of 9', 10]] as const) {
    Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width });
    try {
      const { place, find } = draw(h(GateDots, { ...frame, flights: many, rows: [{ id: 'a', name: '1,000 ft', values }] }));
      const cells = [...place.querySelectorAll('tbody td')].map((c) => c.textContent);
      assert.deepEqual([find('[role="img"]').getAttribute('aria-label'), find('caption').textContent, place.querySelectorAll('svg.wl-chart circle').length, cells.length], [said, said, points, points]);
      assert.equal(said, `a ${cells.filter((c) => c === words.yes).length} of ${cells.filter((c) => c !== words.none).length}`);
    } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
  }
});

test('whole: a phone keeps every flight, with the short names', () => {
  const many = Array.from({ length: 20 }, (_, i) => ({ id: `f${i}`, name: `${i + 1} Nov` })), values = many.map((_, i) => (i < 5 ? 'not' : 'yes'));
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => 340 });
  try {
    const { place, find } = draw(h(GateDots, { ...frame, flights: many, rows: [{ id: 'a', name: '1,000 ft', short: '1,000', values }], whole: true }));
    assert.deepEqual([find('[role="img"]').getAttribute('aria-label'), place.querySelectorAll('svg.wl-chart circle').length, place.querySelectorAll('tbody tr').length, find('.wl-gate-dots__name').textContent], ['a 15 of 20', 20, 20, '1,000']);
  } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
});

test('the key does not name a white point that is not drawn', () => {
  const { place } = draw(h(GateDots, { ...frame, flights, rows: [rows[0]], newest: 'the last flight' }));
  assert.ok(![...place.querySelectorAll('.wl-chart__sign')].some((s) => s.textContent === 'the last flight'));
});

test('a flight is picked by its column: what is said is the word of each gate or the words of the page, and a phone has its own ten', () => {
  let value = GATES.flights[0].id;
  const at = (more = {}) => h(GateDots, { ...GATES, pick: { value, press: 'example', onPick: (id: string) => { value = id; again(at(more)); } }, ...more }), { place, find, again } = draw(at());
  const said = () => find('.wl-chart__on [role="status"]').textContent, slot = () => Number(find('.wl-chart__picked').getAttribute('x')), first = slot();
  assert.equal(said(), '1 Dec, XEXB to XEXA: 1,000 ft stable, 500 ft stable.');
  act(() => { find('[role="slider"]').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'End', bubbles: true })); });
  assert.deepEqual([value, slot() > first, place.querySelectorAll('.wl-chart__picked').length], ['f19', true, 1]);
  again(at({ flights: GATES.flights.map((f) => ({ ...f, said: 'stable at both gates' })) }));
  assert.equal(said(), '20 Dec, XEXB to XEXA: stable at both gates.');
  // One flight alone has nothing to pick from.
  assert.equal(draw(at({ flights: GATES.flights.slice(0, 1), rows: GATES.rows.map((r) => ({ ...r, values: r.values.slice(0, 1) })) })).place.querySelector('[role="slider"], .wl-chart__picked'), null);
  const before = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => 354 });
  try {
    value = 'f3';
    const phone = draw(at());
    assert.deepEqual([phone.find('[role="slider"]').getAttribute('aria-valuemax'), phone.find('[role="status"]').textContent!.startsWith('20 Dec'), phone.place.querySelectorAll('.wl-chart__picked').length], ['10', true, 1], 'one it does not show gives way to the newest');
  } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', before); }
});
