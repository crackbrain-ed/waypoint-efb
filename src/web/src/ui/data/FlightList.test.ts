import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const FlightList = await part('data/FlightList');
const flight = { id: '1', route: 'XEXA to XEXB', date: '2 Jan', aircraft: 'Example Twinjet', figure: '1.24 G', rate: '150 ft/min, good', recorded: true, opens: true };

test('a flight is one press with its route, day, aircraft and landing', () => {
  const told: string[] = [], { find } = draw(h(FlightList, { press: 'flight', onOpen: (id: string) => told.push(id), rows: [{ ...flight, under: { date: '0:52 h', aircraft: 'XX-AAA', figure: 'Score 88' } }] }));
  const row = find('[data-press="flight"]');
  assert.deepEqual([...row.children].slice(0, 4).map((c) => c.textContent), ['XEXA to XEXB', '2 Jan0:52 h', 'Example TwinjetXX-AAA', '1.24 G 150 ft/min, goodScore 88']);
  click(row);
  assert.deepEqual(told, ['1']);
});

test('a landing that was not recorded says so and has no figure; a flight without a page can not be pressed', () => {
  const { place, find } = draw(h(FlightList, { press: 'flight', onOpen: () => {}, rows: [{ ...flight, figure: 'Not recorded', rate: undefined, recorded: false, opens: false, mark: 'Imported' }] }));
  assert.deepEqual([place.querySelector('button'), place.querySelector('.wl-flight-list__figure')], [null, null]);
  assert.deepEqual([find('.wl-flight-list__landing').textContent, find('.wl-flight-list__route').textContent], ['Not recorded', 'XEXA to XEXBImported']);
});
