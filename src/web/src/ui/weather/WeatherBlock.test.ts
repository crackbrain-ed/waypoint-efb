import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';
import type { WeatherCell } from './WeatherBlock.tsx';

const WeatherBlock = await part('weather/WeatherBlock');
const rowsOf = (await part('weather/WeatherBlock', 'rowsOf')) as unknown as (airports: readonly (readonly WeatherCell[])[], least?: number) => string[];
const css = readFileSync(new URL('../../../../../design-system/line/components/weather-block.css', import.meta.url), 'utf8');
const cell = (key: string, text: string | null, more = {}): WeatherCell => ({ key, icon: 'eye', text, ...more });
const CELLS = [cell('arr.wind', '290° 12 kt, gusts 22, crosswind 9', { label: 'Wind' }), cell('arr.visibility', 'over 10 km'), cell('arr.cloud', '1,800 ft', { muted: 'then 1,400' }), cell('arr.runway', '34, ILS'), cell('arr.qnh', 'QNH 1012, TL 70'), cell('arr.atis', 'ATIS L', { mark: 'new' })];
const TIMES = { local: { time: '12:39', word: 'local' }, zulu: '10:39Z', note: 'landing, dark', said: 'local 12:39, 10:39 Zulu, landing, dark' };
const METAR = 'XEXB 100950Z 29012G22KT 9999 -RA BKN018 07/05 Q1012';
const block = (props: object = {}) => draw(h(WeatherBlock, { name: 'XEXB', word: 'light rain', icon: 'weather-rain', cells: CELLS, times: TIMES, metar: METAR, mode: 'brief', onMode: () => {}, modes: { label: 'Weather as', brief: 'Briefing', metar: 'METAR', press: 'wx.mode' }, ...props }));
const shown = (place: Element) => [...place.querySelectorAll('[data-v]')].map((c) => c.getAttribute('data-v'));
/** What each row says, by its name. */
const rows = (place: Element) => Object.fromEntries([...place.querySelectorAll<HTMLElement>('.wl-weather-block__row')].map((r) => [r.dataset.row, r.textContent]));
const ROWS = ['weather', 'times', 'wind', 'visibility', 'qnh', 'runway'];

test('Brief says the name, the weather and every cell it is given, each in its row', () => {
  const { place, find } = block();
  assert.equal(find('h3').textContent, 'XEXB');
  assert.deepEqual(Object.keys(rows(place)), ROWS);
  assert.equal(rows(place).weather, 'light rain');
  assert.deepEqual(shown(place), ['arr.wind', 'arr.visibility', 'arr.cloud', 'arr.qnh', 'arr.atis', 'arr.runway']);
  assert.equal(find('[data-v="arr.wind"]').textContent, 'Wind 290° 12 kt, gusts 22, crosswind 9');
  assert.equal(place.querySelector('.wl-weather-block__metar'), null);
});

test('risk 2: what the picture shows stands there as words', () => {
  for (const word of ['light rain', 'heavy snow', 'fog', 'thunderstorm']) assert.ok(rows(block({ word }).place).weather === word);
});

test('"then" is muted and "new" is bold; neither has a tone of its own', () => {
  const { find, place } = block();
  assert.equal(find('.wl-weather-block__then').textContent, ', then 1,400');
  assert.equal(find('[data-v="arr.atis"] b').textContent, 'new');
  assert.equal(place.querySelector('[data-tone]'), null);
});

test('what is missing leaves its row empty, and no value goes into the row of another', () => {
  const whole = rows(block().place), all = { word: 'light rain', times: TIMES };
  assert.deepEqual(rows(block({ none: 'No weather report', word: null, icon: undefined, metar: null, cells: CELLS.filter((c) => /runway/.test(c.key)) }).place), { weather: 'No weather report', times: whole.times, wind: '', visibility: '', qnh: '', runway: '34, ILS' });
  const without: [object, string][] = [[{ word: null }, 'weather'], [{ times: null }, 'times'], ...ROWS.slice(2).map((row): [object, string] => [{ cells: CELLS.filter((c) => !(row === 'visibility' ? /visibility|cloud/ : row === 'qnh' ? /qnh|atis/ : new RegExp(row)).test(c.key)) }, row])];
  for (const [props, row] of without) assert.deepEqual(rows(block({ ...all, ...props }).place), { ...whole, [row]: '' }, row);
  const missing = block({ cells: CELLS.map((c) => (/visibility|runway/.test(c.key) ? { ...c, text: null } : c)) });
  assert.equal(shown(missing.place).length, 6);
  assert.equal(missing.find('[data-v="arr.runway"]').textContent, '');
  for (const rule of [/__row \{[^}]*min-height: var\(--wl-weather-block-row\)/, /__head \{[^}]*[^-]height: var\(--wl-space-6\)/, /\.wl-weather-block \{[^}]*align-content: start/]) assert.match(css, rule);
});

test('a row goes only where it is empty at every airport shown', () => {
  const runway = CELLS.filter((c) => /runway/.test(c.key)), none = [{ ...runway[0], text: null }];
  assert.deepEqual([[CELLS], [runway], [runway, CELLS.slice(0, 1)], [none, []]].map((all) => rowsOf(all)), [ROWS.slice(2), ['runway'], ['wind', 'runway'], []]);
  assert.deepEqual([rowsOf([runway], 2), rowsOf([], 2)], [['wind', 'runway'], ['wind', 'visibility']]);
  assert.deepEqual(Object.keys(rows(block({ cells: CELLS.slice(0, 1), rows: ['wind'] }).place)), ['weather', 'times', 'wind']);
});

test('before there is weather the town stands beside its airport, and no empty row stays for the clocks', () => {
  const { place, find } = block({ town: 'Sampleville', word: null, icon: undefined, none: 'No weather report', cells: [], times: null, metar: null, rows: [] });
  assert.equal(find('h3').textContent, 'XEXB, Sampleville');
  assert.deepEqual(rows(place), { weather: 'No weather report' });
});

test('METAR is the report as it was sent, under the head, the weather and the times, in the place of the other rows', () => {
  const { place, find } = block({ mode: 'metar' });
  assert.deepEqual(Object.keys(rows(place)), ['weather', 'times']);
  assert.match(css, /__metar \{[^}]*min-height: calc\(var\(--wl-weather-block-row\) \* 4\)/);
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
  assert.equal(rows(block({ times: null }).place).times, '');
});

test('no report says so, and an old one has a clock and its time, said as old', () => {
  const none = block({ none: 'No weather report', word: null, icon: undefined, metar: null, cells: [] });
  assert.equal(none.find('.wl-weather-block__none').textContent, 'No weather report');
  assert.equal(none.find('h3').textContent, 'XEXB');
  const old = block({ age: '08:50Z', ageSaid: 'Old report of', source: 'Report of the sim' }), age = old.find('.wl-weather-block__age');
  assert.equal(old.find('section').getAttribute('data-old'), 'true');
  assert.ok(age.querySelector('svg') && age.textContent === 'Old report of 08:50Z' && old.place.textContent!.includes('Report of the sim'));
  assert.equal(age.querySelector('.wl-said')!.textContent, 'Old report of ');
  assert.equal(block().place.querySelector('.wl-weather-block__age'), null);
});

test('risk 9: a long name stands there whole, in lines of its own over the weather', () => {
  const name = 'XEXB Example City International', { find } = block({ name });
  assert.equal(find('.wl-weather-block__name').getAttribute('data-long'), 'true');
  assert.equal(find('h3').textContent, name);
  assert.equal(block().find('.wl-weather-block__name').getAttribute('data-long'), null);
  assert.doesNotMatch(css, /ellipsis|line-clamp|nowrap|overflow: hidden/);
});

test('an ATIS without a weather report can be read by the same switch, and stands behind a report', () => {
  const ATIS = 'EXAMPLE INFORMATION K, RUNWAY 34 IN USE', none = { none: 'No weather report', metar: null, atis: ATIS, cells: CELLS.slice(3) };
  const brief = block(none);
  assert.equal(brief.place.querySelectorAll('[role="radio"]').length, 2);
  assert.equal(brief.find('.wl-weather-block__none').textContent, 'No weather report');
  assert.deepEqual(shown(brief.place), ['arr.qnh', 'arr.atis', 'arr.runway']);
  const raw = block({ ...none, mode: 'metar' });
  assert.equal(raw.find('.wl-weather-block__metar').textContent, ATIS);
  assert.ok(raw.find('.wl-weather-block__none'));
  assert.equal(block({ atis: ATIS, mode: 'metar' }).find('.wl-weather-block__metar').textContent, METAR);
});

test('an old report is muted as it was sent too', () => {
  const rule = css.split('\n').find((l) => l.includes('[data-old="true"]'))!;
  assert.match(rule, /:is\(.*__caution, .*__now, .*__cell, .*__metar\) \{ color: var\(--wl-color-muted\)/);
  assert.match(css, /__caution \.wl-weather-block__sign \{ color: inherit;/);
  assert.equal(block({ age: '2 h old', mode: 'metar' }).find('section').getAttribute('data-old'), 'true');
});

test('with a list the name is its button, without one there is none; the sim that differs has its line', () => {
  let pressed = 0;
  const { find } = block({ more: { press: 'more.foot', open: false, onPress: () => { pressed++; } }, differs: 'The sim differs: QNH 1009' }), open = find('.wl-weather-block__open');
  click(open);
  assert.equal(pressed, 1);
  assert.deepEqual([open.textContent, open.getAttribute('data-press'), open.getAttribute('aria-expanded')], ['XEXB', 'more.foot', 'false']);
  assert.equal(find('.wl-weather-block__differs').textContent, 'The sim differs: QNH 1009');
  assert.equal(block().place.querySelector('.wl-weather-block__open, .wl-weather-block__differs'), null);
});

test('what is forecast for the landing follows the weather, also over the report as it was sent', () => {
  const forecast = 'then storms at times';
  for (const mode of ['brief', 'metar']) assert.equal(rows(block({ forecast, mode }).place).weather, `light rain, ${forecast}`, mode);
  assert.equal(rows(block({ forecast, word: null }).place).weather, forecast);
  assert.equal(block().place.querySelectorAll('[data-row="weather"] .wl-weather-block__then').length, 0);
  assert.match(css, /__now \.wl-weather-block__then \{ display: inline-block; \}/, 'without room beside the weather it goes whole onto a line of its own');
});

test('a caution stands right under the name, over every row and the report as it was sent', () => {
  for (const mode of ['brief', 'metar']) {
    const { place, find } = block({ caution: 'Wind shear reported', mode });
    assert.equal(find('.wl-weather-block__head').nextElementSibling!.textContent, 'Wind shear reported', mode);
    assert.deepEqual(Object.keys(rows(place)), ['caution', ...(mode === 'brief' ? ROWS : ROWS.slice(0, 2))], mode);
  }
  const beside = block({ cautionRoom: true });
  assert.deepEqual([Object.keys(rows(beside.place))[0], rows(beside.place).caution], ['caution', ''], 'beside an airport with one its place is empty');
});

test('an event stands over the block and takes no room; where something hangs down to it, its place is there without one too', () => {
  const { find } = block({ event: 'Example Morning' });
  assert.equal(find('section').firstElementChild!.className, 'wl-weather-block__event');
  assert.equal(find('section').getAttribute('data-room'), null);
  assert.equal(block({ room: 'form' }).find('section').getAttribute('data-room'), 'form');
  assert.match(css, /\.wl-weather-block__event \{[^}]*align-content: end;[^}]*height: 0;/);
  assert.match(css, /\.wl-weather-block\[data-room\] \{ padding-top: var\(--wl-space-10\); \}/);
  assert.match(css, /\.wl-weather-block\[data-room="form"\] \{ padding-top: var\(--wl-space-7\); \}/);
});
