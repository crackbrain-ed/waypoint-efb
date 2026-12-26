// The light and the weather on the page of a flight, as it is drawn: which airport, how it is told, and what lies over what.
import assert from 'node:assert/strict';
import { after, beforeEach, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { airportViews, reported } from '../../testing/airportViews.ts';
import { footViews } from '../../testing/footViews.ts';
import { act, close, createElement, createRoot, document, source, window } from '../../testing/dom.ts';
import { openLine } from '../../testing/line.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
const { read, write } = await source('/src/wire/keep.ts') as typeof import('../../wire/keep.ts');
const { PageSky } = await source('/src/pages/PageSky.tsx') as typeof import('../PageSky.tsx');
const { airportNames } = await source('/src/airports.ts') as typeof import('../../airports.ts');
/** The window's width, as the rules about it are asked. */
let wide = 1280;
const told = new Set<() => void>();
Object.assign(window, { matchMedia: (query: string) => ({
  get matches() { const [, side, px] = /(min|max)-width: (\d+)px/.exec(query) ?? []; return side === 'min' ? wide >= Number(px) : side === 'max' && wide <= Number(px); },
  addEventListener: (_: string, on: () => void) => told.add(on), removeEventListener: (_: string, on: () => void) => told.delete(on),
}) });
const width = (px: number) => { wide = px; told.forEach((on) => on()); };
beforeEach(() => { wide = 1280; write('weatherFrom', null); write('weatherTo', null); });
type Open = Awaited<ReturnType<typeof openLine>>['page'];
const names = (page: Open) => page.all('.wl-weather-block__name').map((e) => e.textContent);
const option = (page: Open, nth: number, text: string) => page.all('.wl-weather-block')[nth].querySelector<HTMLElement>(`[role="radio"][value="${text}"]`)!;

test('in flight one airport shows under 1,305 px of page, both from there on; before the flight both, and on a phone always one', async () => {
  for (const [name, one] of [['vatsim-taxi-out', 'XEXA'], ['vatsim-climb', 'XEXB'], ['vatsim-cruise', 'XEXB'], ['vatsim-taxi-in', 'XEXB']] as const) {
    const { page, end } = await openLine(load(name));
    for (const [px, shown] of [[390, [one]], [1280, [one]], [1392, [one]], [1393, ['XEXA', 'XEXB']]] as const) {
      act(() => width(px));
      assert.deepEqual(names(page), shown, `${name} at ${px}`);
    }
    end();
  }
  const { page, end } = await openLine(load('plan-loading'));
  for (const [px, shown] of [[390, ['XEXA']], [701, ['XEXA', 'XEXB']], [1280, ['XEXA', 'XEXB']], [1392, ['XEXA', 'XEXB']]] as const) {
    act(() => width(px));
    assert.deepEqual([names(page), page.all('.wl-weather-block--two').length], [shown, 0], `at the stand at ${px}`);
  }
  end();
});

test('each airport has its own switch, and this browser keeps each choice', async () => {
  wide = 1600;
  const first = await openLine(load('vatsim-cruise'));
  first.page.click(option(first.page, 0, 'metar'));
  assert.deepEqual(first.page.all('.wl-weather-block__metar').map((e) => e.textContent!.slice(0, 18)), ['XEXA INFORMATION C']);
  assert.deepEqual([read('weatherFrom'), read('weatherTo')], ['metar', null]);
  first.end();
  const second = await openLine(load('vatsim-descent'));
  assert.equal(second.page.all('.wl-weather-block__metar').length, 1, 'it is still so in another stage');
  second.page.click(option(second.page, 1, 'metar'));
  second.page.click(option(second.page, 0, 'brief'));
  assert.deepEqual([read('weatherFrom'), read('weatherTo')], ['brief', 'metar']);
  second.end();
});

test('risk 5: markup in a report, a name or a reason stands there as typed', async () => {
  const evil = '<b onmouseover="alert(1)">RMK</b>', s = reported(load('vatsim-cruise'), { weather: [evil], unread: [evil] }, { text: `XEXB ${evil}` });
  write('weatherTo', 'metar');
  const { page, end } = await openLine(s);
  assert.equal(page.find('.wl-weather-block__metar').textContent, `XEXB ${evil}`);
  assert.ok(page.find('.wl-weather-block__title').textContent!.includes(evil));
  assert.equal(page.all('[onmouseover]').length, 0);
  end();
  const none = airportViews.none();
  none.flight!.weather!.arrival!.why = evil;
  const other = await openLine(none);
  other.page.click('[data-press="wx.more"]');
  assert.ok(document.querySelector('.wl-popover')!.textContent!.includes(evil));
  assert.equal(document.querySelectorAll('[onmouseover]').length, 0);
  other.end();
});

test('risk 4: without a report there is the sky and nothing on it, and an old report has its age and no picture', async () => {
  for (const [view, said] of [['none', 'No report'], ['old', '2 h 34 min old']] as const) {
    const { page, end } = await openLine(airportViews[view]());
    assert.equal(page.all('.wl-conditions').length, 0, view);
    assert.ok(page.find('.wl-sky-ground').getAttribute('style'), 'the sky stays');
    assert.ok(page.find('.wl-weather-block').textContent!.includes(said), view);
    end();
  }
});

test('risk 4: without the connection the last weather has the time of its report and is drawn no more', async () => {
  const s = airportViews.snow(), w = s.flight!.weather!.arrival!;
  Object.assign(w, { differs: 'wind 20 kt' });
  const { page, end } = await openLine(s, { lost: true });
  assert.equal(page.all('.wl-conditions').length, 0);
  const said = page.find('.wl-weather-block').textContent!;
  assert.ok(said.includes(`report of ${w.at!.slice(11, 16)}Z`), said);
  assert.ok(!said.includes("The sim's weather differs"), 'the sim is not known now');
  end();
});

test('the switch names what was sent: a METAR, or the ATIS', async () => {
  for (const [source, name] of [['atis', 'ATIS'], ['vatsim', 'METAR']] as const) {
    const s = airportViews.snow();
    Object.assign(s.flight!.weather!.arrival!, { source, text: 'XEXB 100950Z 09012KT' });
    const { page, end } = await openLine(s), said = page.find('.wl-weather-block [role="radiogroup"]').textContent!;
    assert.deepEqual(['METAR', 'ATIS'].filter((x) => said.includes(x)), [name]);
    end();
  }
});

test('risk 7: a caution lies over the weather, and the weather under the line', async () => {
  const { page, end } = await openLine(airportViews.storms()), line = page.find('.wl-line'), weather = line.querySelector('.wl-conditions')!;
  for (const over of line.querySelectorAll('.wl-stretch, .wl-line__path, .wl-aircraft, .wl-line-node')) assert.ok(weather.compareDocumentPosition(over) & window.Node.DOCUMENT_POSITION_FOLLOWING, over.className.toString());
  assert.ok(line.querySelector('.wl-stretch[data-kind="storms"]'));
  end();
});

test('the name opens the list: where the report is from, how old it is, and the brief', async () => {
  const { page, end } = await openLine(load('vatsim-descent'));
  page.click('[data-press="wx.more"]');
  const list = document.querySelector('.wl-popover')!;
  for (const words of ['ATIS K', '43 min ago', 'Runway 34: tailwind 6 kt', 'Planned landing fuel 3,400 kg']) assert.ok(list.textContent!.includes(words), words);
  assert.equal(page.find('[data-press="wx.more"]').getAttribute('aria-expanded'), 'true');
  end();
});

test('it moves on the PC alone, and at most 12 arrows of the wind', async () => {
  for (const still of [true, false]) {
    const { page, end } = await openLine(load('vatsim-cruise'), { still });
    assert.equal(page.all('.wl-conditions[data-move], .wl-wind-arrow--sky[data-move]').length > 0, !still);
    assert.ok(page.all('.wl-wind-arrow--sky').length <= 12);
    end();
  }
});

test('the sunset stands on the line, is said in its list, and there is no Charts beside the weather', async () => {
  const { page, end } = await openLine(airportViews.sunset());
  assert.equal(page.find('.wl-sun-mark__time').textContent, 'Sunset 10:26Z');
  assert.ok(page.find('.wl-line__said').textContent!.includes('Sunset 10:26Z'));
  assert.ok(!page.find('.wl-app-shell__foot').textContent!.includes('Charts'));
  // On the line it gives way to other words; in the list of the weather it always is.
  page.click(page.find('[data-press="wx.more"]'));
  assert.deepEqual([...document.querySelectorAll('.wl-popover .wl-more-list__row')].filter((r) => r.querySelector('[data-v="sky.mark"]')).map((r) => r.textContent), ['Sunset on your way10:26Z']);
  end();
});

test('the sky follows the theme, and without a place it is the flat ground tone', async () => {
  const { page, end } = await openLine(load('vatsim-cruise')), root = document.documentElement, was = root.getAttribute('data-wl-theme'), sky = () => page.find('.wl-sky-ground').getAttribute('style');
  const before = sky();
  await act(async () => { root.setAttribute('data-wl-theme', was === 'light' ? 'dark' : 'light'); await new Promise((ok) => setTimeout(ok, 0)); });
  assert.notEqual(sky(), before);
  if (was === null) root.removeAttribute('data-wl-theme'); else root.setAttribute('data-wl-theme', was);
  end();
  const free = await openLine(load('cruise'));
  assert.equal(free.page.find('.wl-sky-ground').getAttribute('data-sky'), 'none');
  free.end();
});

test('S10: a page without a flight has the sky of now where the last flight began, and without one the flat tone', () => {
  const drawn = (told: Snapshot) => {
    const place = document.createElement('div'), root = createRoot(place);
    act(() => root.render(createElement(PageSky, { told })));
    const flat = place.querySelector('.wl-sky-ground')!.getAttribute('data-sky') === 'none';
    act(() => root.unmount());
    return flat;
  };
  const start = load('start-recent'), from = start.recent![0].from!;
  assert.equal(drawn(load('start-empty')), true);
  act(() => airportNames.put({ icao: from, iata: null, name: null, city: null, country: null, lat: -35, lon: -25 }));
  assert.equal(drawn(start), false);
  assert.equal(drawn(load('vatsim-cruise')), false);
});

test('risk 6: in a minute of the cruise the foot is drawn at most twice, while every reading of the sim draws the page', async () => {
  const { useAround } = await source('/src/pages/fly/airports.tsx') as typeof import('./airports.tsx'), { stageModel } = await source('/src/stage/model.ts') as typeof import('../../stage/model.ts');
  const feet = new Set<unknown>(), places = new Set<unknown>();
  let pages = 0;
  const Page = ({ told }: { told: Snapshot }) => {
    const m = stageModel(told, { lost: false });
    assert.ok(m.built);
    const { bands } = useAround({ told, lost: false, still: true }, m);
    pages++;
    feet.add(bands.foot);
    places.add(bands.pictures);
    return null;
  };
  const root = createRoot(document.createElement('div')), at = (seconds: number) => {
    const s = load('vatsim-cruise'), now = new Date(Date.parse(s.now) + seconds * 1000).toISOString(), place = s.flight!.place as { toGoNm: number };
    // The aircraft goes on, and so does every reading.
    Object.assign(s, { now });
    s.sim.lastSampleAt = now;
    place.toGoNm -= seconds * 0.12;
    Object.assign(s.values.groundSpeed, { value: 440 + (seconds % 5) });
    return s;
  };
  // The first drawing asks for the names of the airports; what it learns is no drawing of the minute.
  await act(async () => { root.render(createElement(Page, { told: at(0) })); await new Promise((ok) => setTimeout(ok, 0)); });
  feet.clear();
  pages = 0;
  for (let second = 1; second <= 60; second++) act(() => root.render(createElement(Page, { told: at(second) })));
  assert.ok(pages >= 60, `${pages} drawings of the page`);
  assert.ok(feet.size <= 2 && places.size <= 3, `${feet.size} of the foot, ${places.size} of the pictures`);
  act(() => root.unmount());
});

test('the choice of the pilot is on the page at once: the cells go, the report has the width, and the times stay', async () => {
  const { page, end } = await openLine(footViews.whole()[0]);
  const cells = () => page.all('.wl-weather-block__cell').length, clocks = page.find('.wl-weather-block__clocks').textContent;
  assert.ok(cells() > 4);
  page.click(option(page, 0, 'metar'));
  assert.deepEqual([cells(), page.find('.wl-weather-block').getAttribute('data-raw'), page.find('.wl-weather-block__clocks').textContent], [0, 'true', clocks]);
  end();
});

test('a caution of the report stands in its list with a word, a sign and the colour', async () => {
  const { page, end } = await openLine(footViews.whole()[0]);
  page.click('[data-press="wx.more"]');
  const [row] = document.querySelectorAll('.wl-popover .wl-more-list__row');
  assert.deepEqual([row.querySelector('.wl-tag')?.getAttribute('data-tone'), row.textContent, row.querySelector('use')?.getAttribute('href')], ['caution', 'Wind shear reportedrunway 34 caution', '#wl-i-wind']);
  end();
});
