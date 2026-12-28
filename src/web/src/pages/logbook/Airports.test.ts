// The tab Airports and one airport in the page (H8): a row turns the globe and says its airport, only the arrow opens, and nothing is on the
// globe alone.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { airportsViews } from '../../testing/airportsViews.ts';
import { openAirports } from '../../testing/openBook.ts';
import { act, close, document, source, window, type Page } from '../../testing/dom.ts';
import { settle } from '../../testing/logbook.ts';
import { flightCalls, flightViews } from '../../testing/flightViews.ts';

after(close);
afterEach(() => { window.history.replaceState(null, '', '/'); learn(wholeCatalogue()); });
const { learn } = await source('/src/tools.ts') as typeof import('../../tools.ts');
const { wholeCatalogue } = await import('../../testing/plugins.ts');
const rowOf = (page: Page, code: string) => page.all<HTMLElement>('[data-v="ap.list"] li').find((li) => li.querySelector('b')!.textContent === code)!;
const pickOf = (page: Page, code: string) => rowOf(page, code).querySelector<HTMLElement>('[data-press="ap.pick"]')!;
const openOf = (page: Page, code: string) => rowOf(page, code).querySelector<HTMLElement>('[data-press="ap.open"]')!;
const said = (page: Page) => page.text('[data-v="ap.map"] [role="status"]');
const key = (e: Element, name: string) => act(() => { e.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
const chosen = (page: Page) => page.all('[data-press="ap.pick"][aria-pressed="true"] b').map((b) => b.textContent);

/** The page of an airport is a file of its own, read at the first press. */
const until = async (there: () => boolean) => { for (const end = Date.now() + 20_000; Date.now() < end && !there();) await settle(); };

test('risk 4: a press on a row chooses its airport and says it, and only the arrow opens the page', async () => {
  const { page, end } = await openAirports(airportsViews.full());
  assert.deepEqual(chosen(page), ['XEXA'], 'home is chosen first');
  assert.match(said(page), /^XEXA, home: 8 landings/);
  page.click(pickOf(page, 'XEXD'));
  await settle();
  assert.deepEqual(chosen(page), ['XEXD']);
  assert.match(said(page), /^XEXD: 1 landing, 2 flights with XEXB\.$/);
  assert.equal(page.all('#one-airport').length, 0);
  page.click(openOf(page, 'XEXE'));
  await until(() => page.all('#one-airport').length === 1);
  assert.equal(page.text('#one-airport'), 'XEXE, 1 landing');
  assert.match(window.location.search, /tab=Airports&key=XEXE/);
  assert.equal(page.text('[role="tab"][aria-selected="true"]'), 'Airports');
  page.click(page.find('[data-press="ap.back"]'));
  for (let i = 0; i < 4; i++) await settle();
  assert.equal(page.all('#one-airport').length, 0);
  assert.equal(page.all('[data-v="ap.list"]').length, 1);
  end();
});

test('risk 4: both are buttons of their own for the keys, with a name each; the keys on the globe open nothing', async () => {
  const { page, end } = await openAirports(airportsViews.full());
  for (const e of [pickOf(page, 'XEXB'), openOf(page, 'XEXB')]) assert.deepEqual([e.tagName, e.getAttribute('type'), e.tabIndex], ['BUTTON', 'button', 0]);
  assert.equal(openOf(page, 'XEXB').getAttribute('aria-label'), 'Open XEXB');
  assert.equal(pickOf(page, 'XEXB').contains(openOf(page, 'XEXB')), false);
  key(page.find('[data-press="ap.turn"]'), 'Enter');
  await settle();
  assert.equal(page.all('#one-airport').length, 0);
  end();
});

test('H8.3a: an airport that is chosen already comes back to the middle with the next press on its row; without movement at once', async () => {
  document.documentElement.setAttribute('data-wl-motion', 'still');
  const { page, end } = await openAirports(airportsViews.full()), land = () => page.find('.wl-globe__land').getAttribute('d');
  page.click(pickOf(page, 'XEXE'));
  await settle();
  const middle = land();
  key(page.find('[data-press="ap.turn"]'), 'ArrowLeft');
  await settle();
  assert.notEqual(land(), middle);
  page.click(pickOf(page, 'XEXE'));
  await settle();
  assert.equal(land(), middle);
  end();
  document.documentElement.removeAttribute('data-wl-motion');
});

test('risk 3: with the globe hidden the page says the same: every airport with its landings, every route with its count', async () => {
  const { page, end } = await openAirports(airportsViews.full());
  const spoken = page.all('[data-v="ap.map"] tbody tr').map((tr) => [...tr.children].map((c) => c.textContent!));
  for (const press of ['ap.all', 'ap.routes.all']) page.click(page.find(`[data-press="${press}"]`));
  await settle();
  page.find('[data-v="ap.map"]').remove();
  const airports = page.all('[data-press="ap.pick"]').map((e) => e.textContent!), routes = page.all('[data-v="ap.routes"] tbody tr').map((e) => e.textContent!);
  assert.equal(airports.length + routes.length, spoken.length);
  for (const [name, figure] of spoken) {
    // A flight that stayed where it began has its airport alone.
    const [a, b] = name.split(', '), rows = /flight/.test(figure) ? routes.filter((r) => r.startsWith(b ? `${a} to ${b}` : `${a}, local`)) : airports.filter((r) => r.startsWith(a));
    assert.equal(rows.length, 1, name);
    assert.ok(rows[0].includes(figure.replace(/ flights?$/, '')), `${name}: ${figure}`);
  }
  end();
});

test('"Show all" shows the rest, goes, and leaves the focus with the list', async () => {
  const { page, end } = await openAirports(airportsViews.full());
  assert.equal(page.all('[data-press="ap.pick"]').length, 8);
  page.click(page.find('[data-press="ap.all"]'));
  assert.equal(page.all('[data-press="ap.pick"]').length, 9);
  assert.equal(page.all('[data-press="ap.all"]').length, 0);
  assert.ok(document.activeElement === page.find('[data-v="ap.list"]'));
  end();
});

test('risk 1 and H8.5: imported alone has the globe, the list with "No recorded visit", the start, and nothing of a landing', async () => {
  const { page, end } = await openAirports(airportsViews.imported());
  assert.equal(page.all('.wl-globe__sight').length, 1);
  assert.equal(page.all('[data-press="ap.pick"]').filter((e) => /No recorded visit/.test(e.textContent!)).length, 5);
  assert.equal(page.all('[data-v="ap.routes"], [data-v="ins.g"]').length, 0);
  assert.doesNotMatch(page.text('[data-v="ap.list"]'), / G|ft\/min|\d landing/);
  assert.equal(page.text('[data-press="log.start"]'), 'Start a flight');
  page.click(openOf(page, 'XEXF'));
  await until(() => page.all('#one-airport').length === 1);
  assert.match(page.text('[data-v="ap.one"]'), /XEXF.*No recorded visit.*1 session filed, imported from VATSIM/);
  assert.equal(page.all('.wl-value').length, 0);
  assert.equal(page.text('[data-v="ap.one.taxi"]'), 'A chart starts with two visits whose taxi times can be told.');
  end();
});

test('E12: a newest place opens its airport, and a landing there opens its flight', async () => {
  const view = airportsViews.full(), { page, end } = await openAirports(view), opened = async (press: Element, code: string) => {
    page.click(press);
    await until(() => page.all('#one-airport').length === 1);
    assert.match(page.text('#one-airport'), new RegExp(`^${code}, `));
  };
  const back = async () => { page.click(page.find('[data-press="ap.back"]')); await until(() => page.all('[data-v="ap.list"]').length === 1); };
  await opened(page.all('[data-v="ap.newest"] [data-press="ap.open"]')[0], 'XTWA');
  await back();
  await opened(page.find('[data-press="ap.open"][data-code="XEXA"]'), 'XEXA');
  const here = view.view.logbook.filter((r) => r.to === 'XEXA');
  assert.equal(page.all('[data-v="ap.one.landings"] tbody tr').length, 6);
  page.click(page.find('[data-press="ap.landings.all"]'));
  assert.equal(page.all('[data-v="ap.one.landings"] tbody tr').length, here.length);
  page.click(page.all('[data-v="ap.one.landings"] [data-press="ap.landing"]')[1]);
  await until(() => page.all('#flight').length === 1);
  assert.deepEqual([page.asked, new URLSearchParams(window.location.search).get('flight')], [[], here[1].id]);
  end();
});

test('without a flight and without an import: the first words and the start', async () => {
  const { page, end } = await openAirports(airportsViews.none());
  assert.match(page.text('[role="tabpanel"]'), /Nothing here yet.*Start a flight/);
  assert.equal(page.all('.wl-chart, [data-v="ap.list"]').length, 0);
  end();
});

test('where no place is known there is a sentence and no globe, and the list stays', async () => {
  const { page, end } = await openAirports(airportsViews['imported, no place']());
  assert.equal(page.all('.wl-globe__sight').length, 0);
  assert.match(page.text('[data-v="ap.map"]'), /No position is known for these airports yet/);
  assert.equal(page.all('[data-press="ap.pick"]').length, 1);
  end();
});

test("risk 5: another network's name stands in the sentences, and a plain word without the catalogue", async () => {
  const text = async () => { const { page, end } = await openAirports(airportsViews.full()), all = page.text('[role="tabpanel"]'); end(); return all; };
  assert.match(await text(), /imported from VATSIM/);
  const other = structuredClone(wholeCatalogue()), plugin = other.plugins.find((p) => p.name === 'VATSIM')!;
  Object.assign(plugin, { name: 'Example Net', called: 'Example Net' });
  learn(other);
  const renamed = await text();
  assert.match(renamed, /filed, imported from Example Net/);
  assert.doesNotMatch(renamed, /VATSIM/);
});

test('the names of the services come after the page: the airports and one airport say them then', async () => {
  learn(null);
  const { page, end } = await openAirports(airportsViews.full()), text = () => page.text('[role="tabpanel"]');
  assert.doesNotMatch(text(), /VATSIM/);
  act(() => learn(wholeCatalogue()));
  assert.match(text(), /imported from VATSIM/);
  act(() => learn(null));
  act(() => page.all<HTMLElement>('[data-press="ap.open"]')[0]!.click());
  await until(() => page.all('[data-v="ap.one"]').length > 0);
  assert.match(text(), /imported from/);
  assert.doesNotMatch(text(), /VATSIM/);
  act(() => learn(wholeCatalogue()));
  assert.match(text(), /imported from VATSIM/);
  end();
});

test('a name from the list of airports is drawn as text', async () => {
  const { airportNames } = await source('/src/airports.ts') as typeof import('../../airports.ts');
  const { page, end } = await openAirports(airportsViews.full());
  act(() => airportNames.put({ icao: 'XEXB', iata: null, name: null, city: '<img src=x onerror=alert(1)>', country: null }));
  assert.match(rowOf(page, 'XEXB').textContent!, /<img src=x/);
  assert.equal(page.all('img').length, 0);
  end();
});

test('Back comes to the same place: the chosen airport, the whole list, and the focus on the arrow that was pressed', async () => {
  const { page, end } = await openAirports(airportsViews.full()), asked: unknown[] = [];
  (window as unknown as { HTMLElement: { prototype: Record<string, unknown> } }).HTMLElement.prototype.scrollIntoView = (how: unknown) => asked.push(how);
  for (const press of ['ap.all', 'ap.routes.all']) page.click(page.find(`[data-press="${press}"]`));
  const last = page.all('[data-press="ap.pick"]').at(-1)!, code = last.querySelector('b')!.textContent!, arrow = openOf(page, code) as HTMLElement;
  page.click(last);
  assert.deepEqual(asked.map((how) => (how as { block: string }).block), ['nearest'], 'the globe comes into sight');
  arrow.focus();
  page.click(arrow);
  await until(() => page.all('#one-airport').length === 1);
  assert.equal(document.activeElement?.id, 'one-airport');
  const back = page.find('[data-press="ap.back"]') as HTMLElement;
  back.focus();
  page.click(back);
  for (let i = 0; i < 4; i++) await settle();
  assert.equal(page.all('[data-press="ap.all"], [data-press="ap.routes.all"]').length, 0);
  assert.equal(page.find('[data-press="ap.pick"][aria-pressed="true"] b').textContent, code);
  assert.equal(document.activeElement?.getAttribute('data-code'), code);

  // By the tabs instead of Back: the focus stays on the tab.
  page.click(openOf(page, code));
  await until(() => page.all('#one-airport').length === 1);
  const press = async (name: string) => { const tab = page.all('[role="tab"]').find((t) => t.textContent === name) as HTMLElement; tab.focus(); page.click(tab); for (let i = 0; i < 6; i++) await settle(); };
  await press('Aircraft');
  await press('Airports');
  await until(() => page.all('[data-v="ap.list"]').length === 1);
  assert.equal(document.activeElement?.textContent, 'Airports');
  assert.equal(document.activeElement?.getAttribute('role'), 'tab');
  end();
});

test('Back from an airport a stamp has opened goes on at the stamp, also when the list does not show it yet', async () => {
  const full = airportsViews.full(), all = full.view.airports.airports;
  // The newest place stands last in the list.
  all.push(...all.splice(all.findIndex((a) => a.code === 'XTWA'), 1));
  const { page, end } = await openAirports(full), stamps = page.all('[data-v="ap.newest"] button') as HTMLElement[], listed = page.all('[data-v="ap.list"] li b').map((b) => b.textContent);
  const nth = stamps.findIndex((s) => !listed.includes(s.querySelector('.wl-stamps__code')!.textContent)), code = stamps[nth].querySelector('.wl-stamps__code')!.textContent;
  stamps[nth].focus();
  page.click(stamps[nth]);
  await until(() => page.all('#one-airport').length === 1);
  page.click(page.find('[data-press="ap.back"]'));
  for (let i = 0; i < 4; i++) await settle();
  assert.equal(document.activeElement?.querySelector('.wl-stamps__code')?.textContent, code);
  end();
});

const waysOn = (page: Page) => page.all('[data-press="ap.landing"]').map((e) => e.closest('[data-v]')!.getAttribute('data-v')).filter((v) => v !== 'ap.one.landings');
test('the runway and the winds have one way on to one flight, and each its own where two are chosen', async () => {
  const { page, end } = await openAirports({ view: airportsViews.full().view, code: 'XEXA' }), named = (press: string) => page.find(`[data-press="${press}"]`).getAttribute('aria-valuetext');
  assert.deepEqual(waysOn(page), ['ap.one.runway']);
  key(page.find('[data-press="ap.runway"]'), 'ArrowLeft');
  assert.deepEqual(waysOn(page), ['ap.one.runway', 'ap.one.winds']);
  for (let i = 0; i < 8 && named('ap.wind') !== named('ap.runway'); i++) key(page.find('[data-press="ap.wind"]'), 'ArrowLeft');
  assert.equal(named('ap.wind'), named('ap.runway'));
  assert.deepEqual(waysOn(page), ['ap.one.runway']);
  end();
});

test('where the runway can not be drawn the winds keep their way on', async (t) => {
  const { runwayWords } = await source('/src/stage/insights/onRunway.ts') as typeof import('../../stage/insights/onRunway.ts'), { larger } = runwayWords.words, write = console.error, held = (e: Event) => e.preventDefault();
  window.addEventListener('error', held);
  t.after(() => { runwayWords.words.larger = larger; console.error = write; window.removeEventListener('error', held); });
  runwayWords.words.larger = null as never;
  console.error = () => {};
  const parts: string[] = [], { page, end } = await openAirports({ view: airportsViews.full().view, code: 'XEXA' }, { fault: ({ part }) => { parts.push(part); } });
  await settle();
  assert.deepEqual([[...new Set(parts)], waysOn(page)], [['airport.runway'], ['ap.one.winds']]);
  end();
});

for (const width of [1304, 354]) test(`Back from a flight finds the airport as it was, ${width} wide: the whole list, the height and the focus`, async (t) => {
  const own = Object.getOwnPropertyDescriptor(window.HTMLElement.prototype, 'clientWidth')!;
  Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', { configurable: true, get: () => width });
  t.after(() => Object.defineProperty(window.HTMLElement.prototype, 'clientWidth', own));
  const { page, end } = await openAirports({ view: airportsViews.full().view, code: 'XEXA' }, { ...flightCalls(flightViews.last()) }), rows = () => page.all('[data-v="ap.one.landings"] [data-press="ap.landing"]') as HTMLElement[];
  page.click(page.find('[data-press="ap.landings.all"]'));
  assert.equal(page.all('[data-v="ap.one.landings"] table').length, width > 700 ? 1 : 0);
  const count = rows().length, last = rows().at(-1)!;
  page.find('main').scrollTop = 340;
  last.focus();
  page.click(last);
  await until(() => page.all('#one-airport').length === 0);
  await settle();
  page.click(page.find('[data-press="fl.back"]'));
  await until(() => page.all('#one-airport').length === 1);
  for (let i = 0; i < 4; i++) await settle();
  assert.deepEqual([rows().length, page.find('main').scrollTop, document.activeElement === rows().at(-1)], [count, 340, true]);
  end();
});
