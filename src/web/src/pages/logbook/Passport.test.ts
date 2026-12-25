// The passport and the rhythm in the page (H4): their links, the count beside the one on Airports, and today's lines over the new page.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { act, close, source, window, type Page } from '../../testing/dom.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { airport, passportViews } from '../../testing/passportViews.ts';
import { load } from '../../testing/snapshots.ts';
import type { Insights, Snapshot } from '../../state.ts';

after(close);
afterEach(() => window.history.replaceState(null, '', '/'));
const { airportNames } = await source('/src/airports.ts') as typeof import('../../airports.ts');
const open = (view: Insights, told: Snapshot = load('start-recent'), options = {}) => openLogbook({ told, insights: view, history: historyAt() }, 'Insights', options);
const part = (page: Page, id: string) => page.text(`[aria-labelledby="${id}"]`).replace(/\s+/g, ' ');
const chosen = (page: Page) => page.find('[role="tab"][aria-selected="true"]').textContent;
const lines = (page: Page) => page.all('.wp-banner__title').map((t) => t.textContent!);

test('H4.4: "All airports" opens Airports and "Evenings" opens Evenings', async () => {
  for (const [press, tab] of [['ins.pass.all', 'Airports'], ['ins.rhythm.evenings', 'Evenings']]) {
    const { page, end } = await open(passportViews.full());
    page.click(page.find(`[data-press="${press}"]`));
    await settle();
    assert.equal(chosen(page), tab);
    end();
  }
});

test('risk 1: the countries come with the answer for every airport, and go with one that nobody knows', async () => {
  const { page, end } = await open(passportViews.full());
  assert.match(part(page, 'passport'), /3 airports in 1 country\. Newest stamp first\./);
  end();
  const other = await open(passportViews['a country not known']());
  assert.match(part(other.page, 'passport'), /4 airports\. Newest stamp first\./);
  assert.doesNotMatch(part(other.page, 'passport'), /countr/);
  act(() => airportNames.put({ icao: 'XEXD', iata: null, name: null, city: null, country: 'Sampleland' }));
  assert.match(part(other.page, 'passport'), /4 airports in 2 countries\./);
  other.end();
});

test('risk 2: only a recorded landing gives a stamp', async () => {
  const { page, end } = await open(passportViews['no landing yet']());
  assert.equal(page.all('.wl-stamps li').length, 0);
  assert.match(part(page, 'passport'), /1 airport.*Your first landing at an airport puts a stamp here\./);
  end();
});

test('risk 4: the home page and Airports count the same: one that was only left is in it, one that was only imported is not', async () => {
  const view = passportViews.full();
  view.airports = {
    ...view.airports, airports: [...view.airports.airports, airport('XEXE', 0, { flights: 1 }), airport('XEXF', 0, { imported: 2 })],
    places: [{ code: 'XEXA', lat: 50, lon: 8, flights: 24 }, { code: 'XEXB', lat: 42, lon: 23, flights: 10 }],
    routes: [{ a: 'XEXA', b: 'XEXB', flights: 10, blockMinutes: { value: null, counted: 0, of: 10 }, againstPlan: { value: null, counted: 0, of: 10 }, weight: 4, local: false }],
  };
  const { page, go, end } = await open(view), home = /(\d+) airports/.exec(part(page, 'passport'))![1];
  await go('Airports');
  assert.equal(/(\d+) airports/.exec(page.text('#map-title + p, .wp-panel__sub'))![1], home);
  assert.equal(home, '4');
  end();
});

test("today's lines stand over the new page: the countdown with its press, a changed program's question and the backup's line", async () => {
  const kept: number[] = [], closing = { ...load('start-recent'), closing: load('closing-countdown').closing };
  const first = await open(passportViews.full(), closing, { keepOpen: async (round: number) => { kept.push(round); } });
  assert.match(lines(first.page).join(), /Closing your apps in 30 s/);
  first.page.click(first.page.button('Keep them open'));
  assert.deepEqual(kept, [1]);
  first.end();

  const asks = await open(passportViews.full(), load('app-changed-start'));
  assert.match(lines(asks.page).join(), /has changed since you added it/);
  asks.page.click(asks.page.button("Don't start"));
  assert.deepEqual(asks.page.appAnswers.map(([, start]) => start), [false]);
  asks.end();

  const backup = await open(passportViews.full(), { ...load('start-recent'), backup: { state: 'failed', why: 'noRoom', flight: 'XAMPLE1' } });
  assert.match(lines(backup.page).join(), /The backup after XAMPLE1 could not be made\./);
  assert.ok(backup.page.button('Try again') && backup.page.button('Not now'));
  backup.end();
});

test("they are there on Flights and while the flights are read, never in the new frame's own tree, and nothing stands there without one", async () => {
  const { page, go, end } = await open(passportViews.full(), load('start-recent'), { lost: true });
  assert.equal(page.all('.wp-app__banner').length, 1);
  await go('Flights');
  assert.equal(page.all('.wp-app__banner').length, 1);
  assert.equal(page.all('.wl-root .wp-banner').length, 0);
  end();
  const reading = await openLogbook({ told: load('start-recent'), insights: 'reading', history: historyAt() }, null, { lost: true });
  assert.equal(reading.page.all('.wp-app__banner').length, 1);
  reading.end();
  const calm = await open(passportViews.full());
  assert.equal(calm.page.text('.wl-page-logbook__lines'), '');
  calm.end();
});
