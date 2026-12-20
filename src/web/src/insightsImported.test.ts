import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, render, type Options, type Page } from './testing/dom.ts';
import { load, loadInsights } from './testing/snapshots.ts';
import type { HistoryState, Insights } from './state.ts';

after(close);

const settle = () => act(async () => {});
const state = (more: Partial<HistoryState> = {}): HistoryState =>
  ({ hasId: true, state: 'idle', read: null, total: null, problem: null, preview: null, kept: null, added: null, ...more });

async function open(view: Insights, options: Options = {}) {
  const page = render(load('start-recent'), { insights: async () => structuredClone(view), history: async () => state(), ...options });
  page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent!.trim() === 'Logbook')!);
  await settle();
  page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === 'Insights')!);
  await settle();
  return page;
}
const tab = (page: Page, words: string) => page.click(page.all('.wp-tab').find((a) => a.textContent!.trim() === words)!);
const text = (page: Page) => page.text('main');
const tile = (page: Page, label: string) =>
  page.all('.wp-vital').find((v) => v.querySelector('.wp-vital__label')!.textContent!.trim() === label)!;

test('before any flight, without an import, home offers the history and the first milestones', async () => {
  const page = await open(loadInsights('none'));
  assert.match(text(page), /Nothing here yet, and that is fine/);
  assert.match(text(page), /Start with the flying you have already done/);
  assert.match(text(page), /First flight in your logbook.*Trends.*Goals and your own range/);
  page.button('No flights yet. Start one.');
  for (const name of ['You', 'Aircraft', 'Airports and routes']) {
    tab(page, name);
    assert.doesNotMatch(text(page), /Start with the flying/);
    page.button('No flights yet. Start one.');
  }
  page.unmount();
});

test('before any flight, an import fills home, You and the airport list', async () => {
  const page = await open(loadInsights('imported'));
  assert.match(page.text('.wp-page__lead'), /^6 hours online before your first flight with wayPoint\./);
  assert.match(text(page), /Your VATSIM history is in.*Brought in at 09:00Z\./);
  const rows = page.all('.wp-logbook__row');
  assert.equal(rows.length, 4);
  for (const row of rows) {
    assert.equal(row.getAttribute('data-state'), 'imported');
    assert.equal(row.querySelector('.wp-imported')!.textContent, 'Imported from VATSIM');
    assert.match(row.textContent!, /online–not in VATSIM's history$/);
  }
  assert.match(rows[3].textContent!, /No route: no filing/);
  assert.match(rows[0].querySelector('.wp-route')!.textContent!, /XQABfiled/);
  assert.match(text(page), /1 session has no filing, so no route\. It counts for hours and days, not for airports\./);
  page.button('No flights yet. Start one.');

  tab(page, 'You');
  assert.equal(tile(page, 'Flights').querySelector('.wp-vital__value')!.textContent, '0');
  assert.match(tile(page, 'Online hours').textContent!, /6h.*Imported from VATSIM, not block time/);
  assert.match(tile(page, 'Airports').textContent!, /5 only filed, imported from VATSIM/);
  assert.equal(page.all('.wp-chart__day[data-flights="1"]').length, 4 + 1, 'four days, and the key');
  assert.match(page.find('.wp-chart__day title').textContent!, /1 session imported from VATSIM/);
  const cells = page.all('.wp-chart__cell');
  assert.ok(cells.every((c) => Number(c.getAttribute('data-level')) <= 4));
  assert.ok(cells.some((c) => c.getAttribute('data-level') !== '0'));
  assert.doesNotMatch(text(page), /Landing rate, every landing|Hours by aircraft|Block time/);
  assert.match(text(page), /No flights yet\. Start one\./);

  tab(page, 'Airports and routes');
  assert.match(text(page), /XEXA.*filed, imported from VATSIM/);
  assert.doesNotMatch(text(page), /0 visits|Routes flown most/);
  page.click(page.all('a.wp-list-row')[0]);
  assert.equal(page.text('main h1'), 'XEXA');
  assert.match(text(page), /1 session filed, imported from VATSIM/);
  assert.match(text(page), /Not recorded/);
  assert.doesNotMatch(text(page), /0 visits/);
  tab(page, 'Aircraft');
  page.button('No flights yet. Start one.');
  page.unmount();
});

test('with flights, the tiles, the airports and the measures name the imported part', async () => {
  const view = loadInsights('full-imported');
  const page = await open(view);
  assert.equal(page.all('.wp-logbook__row[data-state="imported"]').length, 3);
  assert.match(text(page), /1 more is a flight wayPoint recorded; it counts there, once\./);
  assert.match(page.all('a.wp-list-row').find((a) => a.textContent!.includes('Airports and routes'))!.textContent!, /3 only filed, imported from VATSIM/);
  tab(page, 'You');
  assert.match(tile(page, 'Flights').textContent!, /19 of 43 online, 3 of them imported from VATSIM/);
  assert.match(tile(page, 'Online hours').textContent!, /4h/);
  assert.match(page.find('#calendar-m').textContent!, /VATSIM's public history, imported/);
  assert.match(page.find('#hours-m').textContent!, /VATSIM's public history, imported/);
  assert.doesNotMatch(page.find('#rate-m').textContent!, /VATSIM/);
  page.unmount();
});

test('without an import nothing on You names one, and the card ends home', async () => {
  const page = await open(loadInsights('full'));
  const last = page.all('.wp-page > *').at(-1)!;
  assert.match(last.textContent!, /Start with the flying you have already done/);
  tab(page, 'You');
  assert.equal(tile(page, 'Online hours'), undefined);
  assert.doesNotMatch(text(page), /VATSIM/);
  page.unmount();
});

test('the rows come 50 at a time', async () => {
  const view = loadInsights('imported');
  view.imported!.rows = Array.from({ length: 120 }, () => view.imported!.rows[0]);
  const page = await open(view);
  const count = () => page.all('.wp-logbook__row[data-state="imported"]').length;
  assert.equal(count(), 50);
  page.click(page.button('Show more'));
  assert.equal(count(), 100);
  page.click(page.button('Show more'));
  assert.equal(count(), 120);
  assert.ok(!page.all('button').some((b) => b.textContent === 'Show more'));
  page.unmount();
});

test('the panel says how it was measured, reads again, and removes only after the question', async () => {
  let asked = 0;
  const page = await open(loadInsights('imported'), {
    insights: async () => structuredClone(loadInsights(asked++ ? 'none' : 'imported')),
    readHistory: async () => state({ state: 'reading', read: 1 }),
    removeHistory: async () => state(),
  });
  const measure = page.find('#imported-m').textContent!;
  for (const words of ["VATSIM's public history", 'time connected, not block time', 'Unclear is not matched', 'from the filing']) {
    assert.ok(measure.includes(words), words);
  }
  page.click(page.button('Remove the imported history'));
  assert.match(page.text('[role="dialog"][aria-modal="true"]'), /It takes out all 4 imported sessions and nothing else\./);
  page.click(page.button('Keep it'));
  assert.deepEqual(page.historyPresses, []);
  page.click(page.button('Remove the imported history'));
  const confirm = page.all('.wp-dialog button').find((b) => b.textContent === 'Remove the imported history')!;
  page.click(confirm);
  await settle();
  assert.deepEqual(page.historyPresses, ['remove']);
  assert.equal(asked, 2);
  assert.match(text(page), /Start with the flying you have already done/);
  page.unmount();
});

test('bringing in again shows the read in the panel', async () => {
  const page = await open(loadInsights('imported'), { readHistory: async () => state({ state: 'reading', read: 1 }) });
  page.click(page.button('Bring in again'));
  await settle();
  assert.match(text(page), /Your VATSIM history is in.*Reading your VATSIM history… ?1 sessions?/);
  page.button('Stop');
  page.unmount();
});
