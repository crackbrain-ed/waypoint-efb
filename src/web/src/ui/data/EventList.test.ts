import assert from 'node:assert/strict';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const EventList = await part('data/EventList');
const press = { airport: 'event.airport', open: 'event.open' }, airports = ['XEXA', 'XEXB'].map((code) => ({ code, label: `${code}, show it` }));

test('an event has its name, time and note; its airports are chosen and its page is opened', () => {
  const told: unknown[] = [];
  const { place } = draw(h(EventList, { press, picked: 'XEXB', onPick: (c: string) => told.push(c), onOpen: (id: string) => told.push(id), rows: [{ id: '1', name: 'Example <b>Morning</b>', when: 'today', note: 'starts in 10 min', airports, opens: true }, { id: '2', name: 'Example Crossing', when: 'until 28 Feb' }] }));
  const [first, second] = place.querySelectorAll('li');
  assert.deepEqual([first.querySelector('b'), first.querySelector('.wl-event-list__name')!.textContent], [null, 'Example <b>Morning</b>']);
  assert.deepEqual([...first.querySelectorAll('[aria-pressed]')].map((b) => [b.getAttribute('aria-label'), b.getAttribute('aria-pressed')]), [['XEXA, show it', 'false'], ['XEXB, show it', 'true']]);
  click(first.querySelector('[data-press="event.airport"]')!);
  click(first.querySelector('[data-press="event.open"]')!);
  assert.deepEqual([told, second.querySelector('button')], [['XEXA', '1'], null]);
});

test('without an event nothing is drawn, and airports that can not be chosen are plain words', () => {
  const { place, again } = draw(h(EventList, { press, rows: [] }));
  assert.equal(place.innerHTML, '');
  again(h(EventList, { press, rows: [{ id: '1', name: 'Example', when: 'today', airports, opens: true }] }));
  assert.deepEqual([place.querySelector('button'), place.querySelector('.wl-event-list__places')!.textContent], [null, 'XEXAXEXB']);
  again(h(EventList, { press, onPick: () => {}, rows: [{ id: '1', name: 'Example', when: 'today', airports: [{ ...airports[0], name: 'Example <b>City</b>' }] }] }));
  assert.deepEqual([place.querySelector('b'), place.querySelector('[data-press="event.airport"]')!.textContent], [null, 'XEXA Example <b>City</b>']);
});
