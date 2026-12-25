// The tab Aircraft and the page of one type in the page (H7): the ways in and out, the drawings, and what stands there with few flights or none.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { aircraftViews } from '../../testing/aircraftViews.ts';
import { openAircraft } from '../../testing/openBook.ts';
import { act, close, window, type Page } from '../../testing/dom.ts';
import { settle } from '../../testing/logbook.ts';
import { loadDebrief, loadInsights } from '../../testing/snapshots.ts';

after(close);
afterEach(() => window.history.replaceState(null, '', '/'));
const part = (page: Page, id: string) => page.text(`[aria-labelledby="${id}"]`).replace(/\s+/g, ' ');
const chosen = (page: Page) => page.find('[role="tab"][aria-selected="true"]').textContent;
const heads = (page: Page) => page.all('.wl-page-logbook__part h2').map((h) => h.textContent);

test('H7.1: the tab has every section, and nothing of the page before', async () => {
  const { page, end } = await openAircraft(aircraftViews.full());
  assert.equal(page.all('.wp-app, .wp-type-card').length, 0);
  assert.deepEqual(heads(page).slice(1), ['How you land each type', 'Your types', 'What the words mean', 'Airframes', 'Fuel burn against plan']);
  assert.equal(page.all('[data-press="ac.open"]').length, 3);
  end();
});

test('a type opens its page, the address holds it, the tab stays marked, and Aircraft goes back', async () => {
  const { page, end } = await openAircraft(aircraftViews['type with a general limit']());
  assert.match(window.location.search, /p=logbook&tab=Aircraft&key=XTRI$/);
  assert.equal(chosen(page), 'Aircraft');
  assert.deepEqual(heads(page), ['XTRI', 'Your last 5 flights on this type', 'Airframes', 'Fuel burn against plan']);
  assert.match(part(page, 'one-type'), /Hard from 1\.75 G, a general limit: wayPoint has no figure for this type\./);
  assert.equal(document.activeElement?.id, 'one-type', 'the name of the type is read out, not ' + document.activeElement?.outerHTML.slice(0, 160));
  page.click(page.find('[data-press="ac.back"]'));
  await settle(); await settle();
  assert.equal(heads(page).includes('Your types'), true);
  assert.match(window.location.search, /p=logbook&tab=Aircraft$/);
  end();
});

test('H7.5: a type that was not told has a page of its own', async () => {
  const { page, end } = await openAircraft(aircraftViews['type not told']());
  assert.equal(heads(page)[0], 'Type not told');
  assert.match(part(page, 'airframes'), /No registration recorded/);
  assert.match(part(page, 'type-trend'), /A trend starts with your fifth flight and two landings that can be told\./);
  end();
});

test('a landing on the type is chosen with the arrows, and Enter opens its debrief', async () => {
  const view = aircraftViews.type(), { page, end } = await openAircraft(view, { debrief: async () => loadDebrief('example') }), chart = page.find('[data-press="ac.landing"]');
  const key = (name: string) => act(() => { chart.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true })); });
  key('ArrowLeft');
  assert.deepEqual(page.asked, []);
  key('Enter');
  await settle();
  assert.deepEqual(page.asked, [view.insights.logbook.filter((r) => r.aircraft === 'XTWN')[1].id]);
  end();
});

test('each type is drawn from the set: its own drawing, and one airliner for all it does not know', async () => {
  const { page, end } = await openAircraft(aircraftViews['types with a drawing']()), drawn = page.all('.wl-page-insights-aircraft__plane').map((p) => p.querySelector('.wl-aircraft')?.innerHTML ?? '');
  assert.equal(drawn.length, 4);
  assert.ok(drawn.every((d) => d.length > 200), 'none is empty or the plain one');
  assert.equal(new Set(drawn).size, 4);
  end();
  const other = await openAircraft(aircraftViews.full()), same = other.page.all('.wl-page-insights-aircraft__plane').map((p) => p.querySelector('.wl-aircraft')!.innerHTML);
  assert.equal(new Set(same).size, 1);
  assert.equal(same[0], drawn[3]);
  other.end();
});

test('no flight and only brought-in ones have the words of today and the way to begin', async () => {
  for (const name of ['none', 'imported'] as const) {
    const { page, end } = await openAircraft({ insights: loadInsights(name) });
    assert.match(page.text('[data-v="log.empty"]'), /^Nothing here yet, and that is fine\./, name);
    assert.equal(page.all('[data-press="log.start"]').length, 1);
    assert.equal(page.all('[data-press="ac.open"]').length, 0);
    end();
  }
});

test('one flight: its row and its limit stand there, the chart waits for the second landing', async () => {
  const { page, end } = await openAircraft(aircraftViews.one());
  assert.match(part(page, 'type-rates'), /A chart starts with two landings that can be told\./);
  assert.match(part(page, 'types'), /1 landing, .*Hard from 1\.75 G, a general limit/);
  assert.doesNotMatch(page.text('[data-v="ac.top"]'), /steadiest/);
  end();
});

test('a name of a type is text and nothing else', async () => {
  const view = aircraftViews.full(), name = '<img src=x onerror=alert(1)>';
  view.insights.types[0].name = name;
  const { page, end } = await openAircraft(view);
  assert.equal(page.all('.wl-page-logbook__part img').length, 0);
  assert.ok(part(page, 'types').includes(name));
  end();
});
