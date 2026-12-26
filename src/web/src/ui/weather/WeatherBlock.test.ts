import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';
import type { WeatherCell } from './WeatherBlock.tsx';

const WeatherBlock = await part('weather/WeatherBlock');
const css = readFileSync(new URL('../../../../../design-system/line/components/weather-block.css', import.meta.url), 'utf8');
const cell = (key: string, text: string | null, more = {}): WeatherCell => ({ key, icon: 'eye', text, ...more });
const CELLS = [cell('arr.wind', '290° 12 kt, gusts 22, crosswind 9', { label: 'Wind' }), cell('arr.visibility', 'over 10 km'), cell('arr.cloud', '1,800 ft', { muted: 'then 1,400' }), cell('arr.runway', '34, ILS'), cell('arr.qnh', 'QNH 1012, TL 70'), cell('arr.atis', 'ATIS L', { mark: 'new' })];
const TIMES = { local: { time: '12:39', word: 'local' }, zulu: '10:39Z', note: 'landing, dark', said: 'local 12:39, 10:39 Zulu, landing, dark' };
const METAR = 'XEXB 100950Z 29012G22KT 9999 -RA BKN018 07/05 Q1012';
const block = (props: object = {}) => draw(h(WeatherBlock, { name: 'XEXB', word: 'light rain', icon: 'weather-rain', cells: CELLS, times: TIMES, metar: METAR, mode: 'brief', onMode: () => {}, modes: { label: 'Weather as', brief: 'Briefing', metar: 'METAR', press: 'wx.mode' }, ...props }));
const shown = (place: Element) => [...place.querySelectorAll('[data-v]')].map((c) => c.getAttribute('data-v'));
const closed = (place: Element) => [...place.querySelectorAll('.wl-weather-block__cells')].map((c) => c.getAttribute('data-closed'));

test('Brief says the name, the weather and every cell it is given, in their order', () => {
  const { place, find } = block();
  assert.equal(find('h3').textContent, 'XEXB, light rain');
  assert.deepEqual(shown(place), CELLS.map((c) => c.key));
  assert.equal(find('[data-v="arr.wind"]').textContent, 'Wind 290° 12 kt, gusts 22, crosswind 9');
  assert.deepEqual(closed(place), [null, null]);
  assert.equal(place.querySelector('.wl-weather-block__metar'), null);
});

test('risk 2: what the picture shows stands there as words', () => {
  for (const word of ['light rain', 'heavy snow', 'fog', 'thunderstorm']) assert.ok(block({ word }).find('h3').textContent!.endsWith(word));
});

test('"then" is muted and "new" is bold; neither has a tone of its own', () => {
  const { find, place } = block();
  assert.equal(find('.wl-weather-block__then').textContent, ', then 1,400');
  assert.equal(find('[data-v="arr.atis"] b').textContent, 'new');
  assert.equal(place.querySelector('[data-tone]'), null);
});

test('a missing value keeps its place, a cell that is left out closes the grid', () => {
  const missing = block({ cells: CELLS.map((c) => (/visibility|runway/.test(c.key) ? { ...c, text: null } : c)) });
  assert.deepEqual(closed(missing.place), [null, null]);
  assert.equal(shown(missing.place).length, 6);
  assert.equal(missing.find('[data-v="arr.runway"]').textContent, '');
  assert.deepEqual(closed(block({ cells: CELLS.filter((c) => !/runway/.test(c.key)) }).place), [null, 'true']);
  assert.deepEqual(closed(block({ cells: CELLS.slice(0, 1) }).place), []);
});

test('METAR is the report as it was sent, with the head and the times and no cell', () => {
  const { place, find } = block({ mode: 'metar' });
  assert.equal(find('.wl-weather-block__metar').textContent, METAR);
  assert.deepEqual(shown(place), []);
  assert.ok(find('.wl-weather-block__times'));
});

test('risk 3: markup in a report, a name or a cell is text', () => {
  const bad = '<b onmouseover="alert(1)">XEXB</b><img src=x onerror=alert(1)>';
  const raw = block({ mode: 'metar', metar: bad });
  assert.equal(raw.find('.wl-weather-block__metar').textContent, bad);
  const brief = block({ name: bad, word: bad, cells: [cell('arr.wind', bad)], age: bad, source: bad });
  assert.ok(brief.place.textContent!.includes(bad));
  for (const { place } of [raw, brief]) assert.equal(place.querySelector('img, [onmouseover], [onerror]'), null);
});

test('the switch says which one is meant, and asks the page for it', () => {
  const asked: string[] = [], { place } = block({ onMode: (m: string) => asked.push(m) }), [, metar] = place.querySelectorAll('[role="radio"]');
  assert.equal(metar.getAttribute('data-press'), 'wx.mode');
  click(metar);
  assert.deepEqual(asked, ['metar']);
  assert.equal(block({ metar: null }).place.querySelector('[role="radio"]'), null, 'nothing to switch to');
});

test('the clocks: local then Zulu, only Zulu without a gap, and one sentence for a screen reader', () => {
  const { find } = block(), said = find('.wl-weather-block__times');
  assert.equal(said.querySelector('.wl-said')!.textContent, TIMES.said);
  assert.equal(said.querySelector('[aria-hidden="true"]')!.textContent, '12:39local10:39Zlanding, dark');
  assert.equal(block({ times: { ...TIMES, local: null } }).find('.wl-weather-block__clocks').childElementCount, 2);
  assert.equal(block({ times: null }).place.querySelector('.wl-weather-block__times'), null);
});

test('no report says so, and an old one its age', () => {
  const none = block({ none: 'No report', word: null, icon: undefined, metar: null, cells: [] });
  assert.equal(none.find('.wl-weather-block__none').textContent, 'No report');
  assert.equal(none.find('h3').textContent, 'XEXB');
  const old = block({ age: '2 h old', source: 'Report of the sim' });
  assert.equal(old.find('section').getAttribute('data-old'), 'true');
  assert.ok(old.place.textContent!.includes('2 h old') && old.place.textContent!.includes('Report of the sim'));
});

test('risk 9: a long name stands there whole, in lines of its own over the weather', () => {
  const name = 'XEXB Example City International', { find } = block({ name });
  assert.equal(find('.wl-weather-block__name').getAttribute('data-long'), 'true');
  assert.equal(find('h3').textContent, `${name} light rain`);
  assert.equal(block().find('.wl-weather-block__name').getAttribute('data-long'), null);
  assert.doesNotMatch(css, /ellipsis|line-clamp/);
});

test('an ATIS without a weather report can be read by the same switch, and stands behind a report', () => {
  const ATIS = 'EXAMPLE INFORMATION K, RUNWAY 34 IN USE', none = { none: 'No report', metar: null, atis: ATIS, cells: CELLS.slice(3) };
  const brief = block(none);
  assert.equal(brief.place.querySelectorAll('[role="radio"]').length, 2);
  assert.equal(brief.find('.wl-weather-block__none').textContent, 'No report');
  assert.deepEqual(shown(brief.place), ['arr.runway', 'arr.qnh', 'arr.atis']);
  const raw = block({ ...none, mode: 'metar' });
  assert.equal(raw.find('.wl-weather-block__metar').textContent, ATIS);
  assert.ok(raw.find('.wl-weather-block__none'));
  assert.equal(block({ atis: ATIS, mode: 'metar' }).find('.wl-weather-block__metar').textContent, METAR);
});

test('an old report is muted as it was sent too', () => {
  const rule = css.split('\n').find((l) => l.includes('[data-old="true"]'))!;
  assert.match(rule, /__cell, .*\[data-old="true"\] \.wl-weather-block__metar \{ color: var\(--wl-color-muted\)/);
  assert.equal(block({ age: '2 h old', mode: 'metar' }).find('section').getAttribute('data-old'), 'true');
});

test('with a list the name is its button, without one there is none; the sim that differs has its line', () => {
  let pressed = 0;
  const { find } = block({ more: { press: 'more.foot', open: false, onPress: () => { pressed++; } }, differs: 'The sim differs: QNH 1009' }), open = find('.wl-weather-block__open');
  click(open);
  assert.equal(pressed, 1);
  assert.deepEqual([open.textContent, open.getAttribute('data-press'), open.getAttribute('aria-expanded')], ['XEXB, light rain', 'more.foot', 'false']);
  assert.equal(find('.wl-weather-block__differs').textContent, 'The sim differs: QNH 1009');
  assert.equal(block().place.querySelector('.wl-weather-block__open, .wl-weather-block__differs'), null);
});

test('one or two columns, an event over the name', () => {
  assert.ok(block({ columns: 2 }).find('.wl-weather-block--two'));
  assert.equal(block().place.querySelector('.wl-weather-block--two'), null);
  assert.equal(block({ event: 'Example Morning' }).find('section').firstElementChild!.textContent, 'Example Morning');
});

test('many words have the whole row in half a block of a narrow window, and nothing is left out for them', () => {
  const few = block({ columns: 2 }), many = block({ columns: 2, word: 'thunderstorm with heavy rain' });
  assert.deepEqual([few, many].map((b) => b.find('section').classList.contains('wl-weather-block--many')), [false, true]);
  assert.equal(many.place.textContent, few.place.textContent!.replace('light rain', 'thunderstorm with heavy rain'));
  assert.match(css, /\.wl-weather-block--many \.wl-weather-block__head \{ grid-column: 1 \/ -1; \}/);
});

test('what is forecast for the landing stands once, right under its time; not beside the report as it was sent', () => {
  const forecast = 'storms at times at landing', { place, find } = block({ forecast });
  assert.equal(find('.wl-weather-block__later').textContent, forecast);
  assert.equal(place.textContent!.split(forecast).length, 2);
  assert.ok(find('.wl-weather-block__later').previousElementSibling === find('.wl-weather-block__times'));
  assert.equal(block({ forecast, mode: 'metar' }).place.textContent!.includes(forecast), false);
  assert.equal(block().place.querySelectorAll('.wl-weather-block__later').length, 0);
});

test('an event stands over the block and takes no room; where something hangs down to it, its place is there without one too', () => {
  const { find } = block({ event: 'Example Morning' });
  assert.equal(find('section').firstElementChild!.className, 'wl-weather-block__event');
  assert.equal(find('section').getAttribute('data-room'), null);
  assert.equal(block({ room: true }).find('section').getAttribute('data-room'), 'true');
  assert.match(css, /\.wl-weather-block__event \{[^}]*align-content: end;[^}]*height: 0;/);
  assert.match(css, /\.wl-weather-block\[data-room="true"\] \{ padding-top: var\(--wl-space-8\); \}/);
});
