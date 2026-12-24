// The city drawn for an airport (plan 1.0.12, V2): one fixed table, the airfield for everything else, in all four places.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { runInNewContext } from 'node:vm';
import { stamps } from '../../insightsHome.ts';
import { AIRFIELD, SKYLINES, skylineOf } from './skyline.ts';
import { act, close, render, source } from '../../testing/dom.ts';
import { airport } from '../../testing/airports.ts';
import { load, loadDebrief, loadInsights } from '../../testing/snapshots.ts';
import { entry, planned } from '../../testing/start.ts';
import type { Snapshot } from '../../state.ts';

after(close);

/** The ids skylines.js puts on window.wpSkylines, read the way the page loads it. */
function drawn(): string[] {
  const window: { wpSkylines?: string[] } = {};
  const document = { body: null, querySelector: () => null, addEventListener: () => {} };
  runInNewContext(readFileSync(new URL('../../../../../design-system/skylines.js', import.meta.url), 'utf8'), { window, document });
  return window.wpSkylines ?? [];
}

test('every airport of the table draws its city, and every symbol of the table is drawn by skylines.js', () => {
  const ids = drawn();
  assert.ok(ids.includes(AIRFIELD), 'the airfield');
  for (const [code, id] of Object.entries(SKYLINES)) {
    assert.equal(skylineOf(code), id, code);
    assert.ok(ids.includes(id), `${code}: ${id} is drawn`);
    assert.match(code, /^[A-Z]{4}$/, code);
  }
  // The four cities drawn today, each with at least one airport.
  assert.deepEqual([...new Set(Object.values(SKYLINES))].sort(), ['sky-athens', 'sky-cologne', 'sky-frankfurt', 'sky-sofia']);
});

test('risk 1: a code from a plan or typed never builds a name; anything not in the table is the airfield', () => {
  const some = Object.keys(SKYLINES)[0];
  for (const code of [null, undefined, '', 'XEXA', 'XEXB', some.toLowerCase(), ` ${some}`, `${some} `, `${some}"><script>alert(1)</script>`,
    '"><script>alert(1)</script>', 'sky-sofia', '__proto__', 'constructor', 'toString', 'hasOwnProperty', '#sky-sofia']) {
    assert.equal(skylineOf(code), AIRFIELD, String(code));
  }
});

/** Every symbol drawn on the page: what each `use` of a skyline points at. */
const hrefs = (root: ParentNode, selector: string) => [...root.querySelectorAll(selector)].map((u) => u.getAttribute('href'));
const known = new Set([AIRFIELD, ...Object.values(SKYLINES)].map((id) => `#${id}`));
const [cityA, cityB] = ['LBSF', 'EDDK'];

function flight(name: 'prepare' | 'on-stand', from: string | null, to: string | null): Snapshot {
  const s = load(name);
  const f = s.flight!;
  if (f.start) Object.assign(f.start, { from, to });
  if (f.plan) Object.assign(f.plan, { from, to });
  return s;
}

test('at the stand the departure stands behind the aircraft, and the ticket has both ends', () => {
  for (const [from, to, sky, ends] of [
    ['XEXA', 'XEXB', '#sky-airfield', ['#sky-airfield', '#sky-airfield']],
    [cityA, cityB, '#sky-sofia', ['#sky-sofia', '#sky-cologne']],
  ] as const) {
    const page = render(flight('prepare', from, to));
    assert.deepEqual(hrefs(page.app, '.ol-instr use.ol-g-sky'), [sky], `${from} stand`);
    assert.deepEqual(hrefs(page.app, '.fx-route__art use'), ends, `${from} ticket`);
    // Decoration: hidden from screen readers, and the stand keeps its terminal, jetway and ground line.
    assert.ok(page.app.querySelector('.fx-route__art')!.getAttribute('aria-hidden'));
    assert.ok(page.app.querySelector('.ol-instr .ol-g-post') && page.app.querySelector('.ol-instr .ol-g-ground'));
    page.unmount();
  }
});

test('once parked the arrival stands behind the aircraft', () => {
  for (const [to, sky] of [['XEXB', '#sky-airfield'], [cityB, '#sky-cologne']] as const) {
    const page = render(flight('on-stand', 'XEXA', to));
    assert.deepEqual(hrefs(page.app, '.ol-instr use.ol-g-sky'), [sky], to);
    page.unmount();
  }
});

test('V2.4: an airport nobody named yet draws the airfield, not an empty box', () => {
  const page = render(flight('prepare', null, null));
  assert.deepEqual(hrefs(page.app, '.fx-route__art use'), ['#sky-airfield', '#sky-airfield']);
  assert.deepEqual(hrefs(page.app, '.ol-instr use.ol-g-sky'), ['#sky-airfield']);
  page.unmount();
});

async function debrief(from: string, to: string) {
  const d = loadDebrief('scored');
  Object.assign(d.start!, { from, to });
  const s = load('on-stand');
  s.flight!.id = d.id;
  const page = render(s, { debrief: async () => d });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  return page;
}

test('both ends of the debrief graph draw their airport', async () => {
  for (const [from, to, ends] of [['XEXA', 'XEXB', ['#sky-airfield', '#sky-airfield']], [cityA, cityB, ['#sky-sofia', '#sky-cologne']]] as const) {
    const page = await debrief(from, to);
    assert.deepEqual(hrefs(page.app, '.wp-profile__art use'), ends, from);
    page.unmount();
  }
});

async function insights(last: string | null, stamp: string | null) {
  const view = loadInsights('full');
  view.home.latest = loadDebrief('scored');
  if (last) view.logbook[0].to = last;
  const first = stamps(view)[0].code;
  const visited = view.airports.airports.find((a) => a.code === first)!;
  if (stamp) visited.code = stamp;
  const page = render(load('start-recent'), { insights: async () => view });
  const press = (among: string, words: string) => page.click([...page.app.querySelectorAll<HTMLElement>(among)].find((a) => a.textContent!.trim() === words)!);
  press('.wp-nav-rail__item', 'Logbook');
  await act(async () => {});
  press('.wp-tab', 'Insights');
  await act(async () => {});
  return page;
}

test('the Insights hero draws the last arrival, and each stamp its airport', async () => {
  const plain = await insights(null, null);
  assert.ok(hrefs(plain.app, '.ix-hero__art use, .ix-stamp__art use').every((h) => h === '#sky-airfield'));
  plain.unmount();
  const page = await insights(cityA, cityB);
  assert.deepEqual(hrefs(page.app, '.ix-hero__art use'), ['#sky-sofia']);
  assert.ok(hrefs(page.app, '.ix-stamp__art use').includes('#sky-cologne'));
  assert.ok(page.app.querySelector('.ix-stamps')!.textContent!.includes(cityB));
  page.unmount();
});

test('every picture on every page is one of the table\'s symbols, hidden from screen readers', async () => {
  const pages = [render(flight('prepare', `${cityA}"><script>`, 'lbsf')), render(flight('on-stand', null, cityB)), await debrief(cityA, '"><b>'), await insights(cityA, cityB)];
  for (const page of pages) {
    const uses = [...page.app.querySelectorAll('svg.wp-skyline use, use.ol-g-sky')];
    assert.ok(uses.length > 0);
    for (const use of uses) {
      assert.ok(known.has(use.getAttribute('href')!), use.getAttribute('href')!);
      assert.ok(use.closest('[aria-hidden="true"]'), use.getAttribute('href')!);
    }
    page.unmount();
  }
});

test('a code typed in lower case is upper-cased where it is entered, so the typed airport draws its city', async () => {
  // The shipped directory knows both; the page under test has only what is put into it.
  const { airportNames } = await source('/src/airports.ts');
  for (const icao of [cityA, cityB]) airportNames.put({ icao, iata: null, name: null, city: null, country: null });
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'XTWN')], lastFlown: 'X-EXMP', from: null });
  snapshot.setup = { ...snapshot.setup, vatsim: 'saved' };
  const page = render(snapshot);
  page.click(page.button('Free flight'));
  airport(page, '#fly-from', cityA.toLowerCase());
  airport(page, '#fly-to', cityB.toLowerCase());
  page.click(page.find('.fx-dispatch'));
  await act(async () => {});
  const posted = page.started.at(-1)!;
  assert.deepEqual([posted.from, posted.to], [cityA, cityB]);
  page.unmount();
  // The flight then starts with those codes: the pass and the stand draw the cities.
  const started = render(flight('prepare', posted.from, posted.to || null));
  assert.deepEqual(hrefs(started.app, '.fx-route__art use'), ['#sky-sofia', '#sky-cologne']);
  started.unmount();
});

test('V2.4: the debrief\'s arrival nobody named draws the airfield, as frame 11 draws its arrival', async () => {
  const d = loadDebrief('cant-tell');
  const s = load('on-stand');
  s.flight!.id = d.id;
  const page = render(s, { debrief: async () => d });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  assert.ok(page.app.querySelector('.wp-profile__cap--arr.wp-profile__cap--empty'));
  assert.deepEqual(hrefs(page.app, '.wp-profile__cap--arr .wp-profile__art use'), ['#sky-airfield']);
  page.unmount();
});
