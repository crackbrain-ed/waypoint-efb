import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part, window } from '../../testing/ui.ts';
import type { Airport } from './airports.tsx';

const Foot = await part('lib/airports', 'Foot');
const one = (end: Airport['end'], more: Partial<Airport> = {}): Airport => ({ end, icao: end === 'from' ? 'XEXA' : 'XEXB', word: 'dry', icon: null, age: null, none: null, sent: null, sentAs: 'METAR', differs: null, cells: [], picture: {}, first: end === 'from', city: 'off', drawing: 'airfield', onLine: null, ...more });
const foot = (airports: Airport[], more = {}) => h(Foot, { airports, phone: false, ground: true, wire: 'example', modes: { label: 'Weather as', brief: 'Briefing', press: 'example' }, of: () => ({ mode: 'brief', onMode: () => {} }), ...more });
const rows = (place: Element) => [...place.querySelectorAll('.wl-weather-block')].map((b) => [...b.querySelectorAll<HTMLElement>('.wl-weather-block__row')].map((r) => r.dataset.row));

test('before the flight both airports have the rows of the one with more, whichever it is, and the place of its caution', () => {
  const more = { caution: 'Wind shear reported', cells: [{ key: 'x.runway', text: '34' }] }, whole = ['caution', 'weather', 'times', 'wind', 'runway'];
  for (const airports of [[one('from', more), one('to')], [one('from'), one('to', more)]]) assert.deepEqual(rows(draw(foot(airports)).place), [whole, whole]);
  assert.deepEqual(rows(draw(foot([one('from'), one('to')])).place), Array(2).fill(['weather', 'times', 'wind', 'visibility']));
});

test('the room for what hangs from the line goes in flight alone, under many questions', () => {
  const room = (more: object) => draw(foot([one('from')], more)).find('section').getAttribute('data-room');
  assert.deepEqual([room({}), room({ crowded: true }), room({ crowded: true, ground: false }), room({ ground: false })], ['line', 'line', 'none', 'line']);
});

test('where a row of one airport needs a second line, the same row of the other has as much room, and no longer than it is needed', () => {
  const { prototype } = window.HTMLElement, was = Object.getOwnPropertyDescriptor(prototype, 'offsetHeight')!;
  Object.defineProperty(prototype, 'offsetHeight', { configurable: true, get(this: HTMLElement) { return /long/.test(this.textContent!) ? 48 : 24; } });
  try {
    const { place, again } = draw(foot([one('from'), one('to', { word: 'a long weather' })]));
    const kept = () => [...place.querySelectorAll('.wl-weather-block')].map((b) => [...b.querySelectorAll<HTMLElement>('[data-row]')].map((r) => r.style.marginBottom).join());
    assert.deepEqual(kept(), ['24px,,,', ',,,']);
    again(foot([one('from', { word: 'a long weather' }), one('to')]));
    assert.deepEqual(kept(), [',,,', '24px,,,']);
    again(foot([one('from'), one('to')]));
    assert.deepEqual(kept(), [',,,', ',,,']);
  } finally { Object.defineProperty(prototype, 'offsetHeight', was); }
});
