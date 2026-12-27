import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part, window } from '../../testing/ui.ts';

const FlightList = await part('data/FlightList');
const flight = { id: '1', route: 'XEXA to XEXB', date: '2 Jan', aircraft: 'Example Twinjet', figure: '1.24 G', rate: '150 ft/min, good', recorded: true, opens: true };

test('a flight is one press with its route, day, aircraft and landing', () => {
  const told: string[] = [], { find } = draw(h(FlightList, { press: 'flight', onOpen: (id: string) => told.push(id), rows: [{ ...flight, under: { date: '0:52 h', aircraft: 'XX-AAA', figure: 'Score 88' } }] }));
  const row = find('[data-press="flight"]');
  assert.deepEqual([...row.children].slice(0, 4).map((c) => c.textContent), ['XEXA to XEXB', '2 Jan0:52 h', 'Example TwinjetXX-AAA', '1.24 G 150 ft/min, goodScore 88']);
  click(row);
  assert.deepEqual(told, ['1']);
});

test('the names of the airports stand under the route, and without them there is no empty line', () => {
  const { place, find } = draw(h(FlightList, { press: 'flight', onOpen: () => {}, rows: [{ ...flight, names: 'Exampleton to Sampleville', mark: 'Imported' }, { ...flight, id: '2' }] }));
  assert.deepEqual([...find('.wl-flight-list__route').querySelectorAll('.wl-flight-list__under')].map((e) => e.textContent), ['Exampleton to Sampleville', 'Imported']);
  assert.equal(place.querySelectorAll('.wl-flight-list__route')[1].children.length, 0);
});

test('a landing that was not recorded says so and has no figure; a flight without a page can not be pressed', () => {
  const { place, find } = draw(h(FlightList, { press: 'flight', onOpen: () => {}, rows: [{ ...flight, figure: 'Not recorded', rate: undefined, recorded: false, opens: false, mark: 'Imported' }] }));
  assert.deepEqual([place.querySelector('button'), place.querySelector('.wl-flight-list__figure')], [null, null]);
  assert.deepEqual([find('.wl-flight-list__landing').textContent, find('.wl-flight-list__route').textContent], ['Not recorded', 'XEXA to XEXBImported']);
});

test('in a narrow place, on a phone or in half a page, the day stands under the route; a wide one has columns', () => {
  const list = h(FlightList, { press: 'flight', onOpen: () => {}, rows: [flight] }), own = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  const narrow = (width: number) => { Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width }); return draw(list).find('ul').hasAttribute('data-narrow'); };
  try { assert.deepEqual([390, 493, 640, 641, 1200].map(narrow), [true, true, true, false, false]); } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', own); }
});

test('with columns of its own each row says their names itself; where there is no room its figures stand under each other', () => {
  const columns = { flight: 'Flight', stood: 'What stood out', block: 'Block', landing: 'Touchdown', score: 'Landing score' }, row = { ...flight, rate: 'good, 150 ft/min', stood: '6 min late into the descent', block: '52 min', score: '92', scored: true };
  const list = h(FlightList, { press: 'flight', onOpen: () => {}, columns, rows: [row, { ...row, id: '2', score: 'No score', scored: false }] }), own = Object.getOwnPropertyDescriptor(window.Element.prototype, 'clientWidth')!;
  const at = (width: number) => { Object.defineProperty(window.Element.prototype, 'clientWidth', { configurable: true, get: () => width }); const { place } = draw(list); return { head: place.querySelector('[aria-hidden]')?.textContent, rows: [...place.querySelectorAll('[data-press]')].map((r) => r.textContent) }; };
  try {
    assert.deepEqual(at(760), { head: 'FlightWhat stood outBlockTouchdownLanding score', rows: ['92', 'No score'].map((s) => `XEXA to XEXB2 JanExample TwinjetWhat stood out 6 min late into the descentBlock 52 minTouchdown 1.24 Ggood, 150 ft/minLanding score ${s}`) });
    assert.deepEqual(at(759).rows[0], 'XEXA to XEXB2 JanExample TwinjetWhat stood out 6 min late into the descentTouchdown 1.24 Ggood, 150 ft/minBlock: 52 minLanding score: 92');
    assert.match(at(759).rows[1]!, /Landing score: No score$/);
  } finally { Object.defineProperty(window.Element.prototype, 'clientWidth', own); }
});
