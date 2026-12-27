// The tab You in the page (H6): its sections in every state, where a figure comes from, a landing that is chosen, and "Turn on".
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { act, close, document, source, window, type Page } from '../../testing/dom.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { load, loadDebrief } from '../../testing/snapshots.ts';
import { youViews } from '../../testing/youViews.ts';
import type { Insights } from '../../state.ts';

after(close);
afterEach(() => window.history.replaceState(null, '', '/'));
const { everyLanding } = await source('/src/stage/insights/everyLanding.ts') as typeof import('../../stage/insights/everyLanding.ts');
const tools = await source('/src/tools.ts') as typeof import('../../tools.ts');
const open = (view: Insights, options = {}) => openLogbook({ told: load('vatsim-cruise'), insights: view, history: historyAt() }, 'You', options);
const heads = (page: Page) => page.all('.wl-page-logbook__part h2').map((h) => h.id);
const text = (page: Page, of: string) => page.all(`[data-v="${of}"]`).map((e) => e.textContent!.replace(/\s+/g, ' ').trim()).join(' ');
const main = (page: Page) => page.text('.wl-page-logbook__part').replace(/\s+/g, ' ');
const turnOn = (page: Page) => page.all<HTMLButtonElement>('[data-press="ins.unmute"]');

test('every section stands in its place, the muted notes last, and none of today\'s page', async () => {
  const { page, end } = await open(youViews.full());
  assert.deepEqual(heads(page), ['you', 'story', 'marks', 'calendar', 'hours', 'scores', 'months', ...(everyLanding ? ['landings'] : []), 'milestones', 'muted']);
  assert.equal(page.all('[data-press="log.measured"]').length, everyLanding ? 8 : 7);
  end();
  const other = await open(youViews['no import']());
  assert.equal(text(other.page, 'you.muted'), 'None.');
  assert.doesNotMatch(main(other.page), /imported|VATSIM/);
  other.end();
});

test('risk 4: imports alone show the figures, the calendar and the hours; nothing at all has its sentence; both have the way to Fly', async () => {
  const { page, end } = await open(youViews.imported());
  assert.deepEqual(heads(page), ['you', 'calendar', 'hours']);
  assert.deepEqual(page.all('.wl-page-insights-you__figures .wl-value__name').map((e) => e.textContent), ['On VATSIM']);
  assert.match(text(page, 'ins.imported'), /imported/);
  assert.equal(page.all('[data-press="log.start"]').length, 1);
  end();
  const none = await open(youViews.none());
  assert.deepEqual(heads(none.page), []);
  assert.match(main(none.page), /^Nothing here yet, and that is fine\..*Start a flight$/);
  none.end();
});

test('each figure opens where it comes from, and closes to it', async () => {
  const { page, end } = await open(youViews.full()), figures = page.all<HTMLButtonElement>('[data-press="you.how"]');
  assert.equal(figures.length, 4);
  for (const figure of figures) {
    figure.focus();
    page.click(figure);
    assert.match(document.querySelector('.wl-popover')!.textContent!, /Source.*Age.*Method.*Method insights 1/);
    act(() => { document.activeElement!.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); });
    assert.equal(document.querySelectorAll('.wl-popover').length, 0);
    assert.ok(document.activeElement === figure);
  }
  end();
});

test('four months stand there and one press shows all; a mark opens its flight; a year opens and leads back', async () => {
  const { page, end } = await open(youViews.full(), { debrief: async () => loadDebrief('example') }), months = () => page.all('[data-v="you.story"] h3').map((h) => h.textContent);
  assert.deepEqual(months(), ['January 2026', 'December 2025', 'November 2025', 'October 2025']);
  page.click(page.button('Show all months'));
  assert.deepEqual([months().length, months().at(-1)], [9, 'May 2025']);
  assert.equal(document.activeElement!.querySelector('h3')?.textContent, 'September 2025');
  page.click(page.find('[data-press="you.year"]'));
  for (const until = Date.now() + 20_000; Date.now() < until && !page.all('#year').length;) await settle();
  assert.equal(document.activeElement!.id, 'year');
  assert.match(main(page), /^You2025 ?36 flights, 57 hours of air time ?First landings with wayPoint at /);
  // A line of a year that is one flight opens it, and its way back is that year.
  const line = page.find('[data-v="year.lines"] [data-press="you.mark"]');
  line.focus();
  page.click(line);
  for (const until = Date.now() + 20_000; Date.now() < until && !page.all('#flight').length;) await settle();
  assert.equal(page.text('[data-press="fl.back"]'), '2025');
  page.click(page.find('[data-press="fl.back"]'));
  for (const until = Date.now() + 20_000; Date.now() < until && !page.all('#year').length;) await settle();
  assert.equal((document.activeElement as HTMLElement).dataset.press, 'you.mark');
  page.click(page.find('[data-press="year.back"]'));
  for (const until = Date.now() + 20_000; Date.now() < until && !page.all('#story').length;) await settle();
  assert.equal(months().length, 9);
  page.click(page.find('[data-press="you.mark"]'));
  for (const until = Date.now() + 20_000; Date.now() < until && !page.all('#flight').length;) await settle();
  assert.equal(window.location.search, `?p=logbook&tab=Flights&flight=${youViews.full().marks!.longest.flight!.id}`);
  assert.equal(page.text('[data-press="fl.back"]'), 'You');
  window.history.replaceState(null, '', '/');
  end();
});

test('the newest firsts stand there with the next one, and one press shows all', async () => {
  const { page, end } = await open(youViews.full()), names = () => page.all('[data-v="you.milestones"] b').map((b) => b.textContent);
  assert.equal(names().length, 7);
  assert.equal(names().at(-1), '100 hours');
  page.click(page.button('Show all 13'));
  assert.equal(names().length, 14);
  assert.ok(names().includes('First flight in your logbook'));
  assert.equal(page.all('[data-press="you.firsts"]').length, 0);
  assert.ok(document.activeElement === page.find('[data-v="you.milestones"]'));
  end();
});

test('a score that is chosen is said, and Enter opens its debrief', async () => {
  const { page, end } = await open(youViews.full(), { debrief: async () => loadDebrief('example') }), chart = page.find('[data-press="you.score"]');
  const key = (name: string) => act(() => { chart.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true })); });
  key('ArrowLeft');
  assert.match(text(page, 'you.scores'), /landing score/);
  key('Enter');
  await settle();
  assert.deepEqual(page.asked, [youViews.full().logbook[1].id]);
  end();
});

test('risk 3: "Turn on" is sent once, the row goes with the answer, and the focus stays where it is said', async () => {
  const view = youViews.full(), { page, sent, end } = await open(view);
  page.click(turnOn(page)[0]);
  act(() => turnOn(page)[0].click());
  assert.equal(sent.length, 1);
  assert.deepEqual([sent[0].url, sent[0].body], ['/api/insights/mutes/remove', { topic: 'slowEarlier' }]);
  assert.equal(turnOn(page).length, 2, 'it stands until the core has answered');
  // The other one can go meanwhile; it was turned on in another window, and the core takes that without an error.
  await sent[0].answer({ ...view.coaching, muted: [view.coaching.muted[1]] });
  assert.match(text(page, 'you.muted'), /^Descent timing notes ?For good ?Turn on$/);
  assert.equal(document.activeElement!.textContent, 'Approach speed notes are on again.');
  page.click(turnOn(page)[0]);
  await sent[1].answer({ ...view.coaching, muted: [] });
  assert.equal(text(page, 'you.muted'), 'None.');
  assert.equal(document.activeElement!.textContent, 'Descent timing notes are on again.');
  end();
});

test('a refusal says why at its row, and the row stays', async () => {
  const { page, sent, end } = await open(youViews.full());
  page.click(turnOn(page)[1]);
  await sent[0].answer({ error: { code: 'cant-save', message: "wayPoint can't save it." } }, 500);
  assert.match(text(page, 'you.muted'), /Descent timing notes ?For good ?wayPoint can't save it\. ?Turn on$/);
  assert.equal(turnOn(page)[1].disabled, false);
  end();
});

test('risk 5: the network has the name the catalogue gives it, and the plain word without one', async () => {
  const said = async (catalogue: Parameters<typeof tools.learn>[0]) => {
    act(() => tools.learn(catalogue));
    let all = '';
    for (const view of [youViews.full(), youViews.imported()]) {
      const { page, end } = await open(view, { plugins: () => new Promise(() => {}) });
      act(() => tools.learn(catalogue));
      page.update(load('vatsim-cruise'));
      all += main(page);
      page.click(page.find('[data-v="ins.imported"] button'));
      all += document.querySelector('.wl-popover')!.textContent;
      end();
    }
    act(() => tools.learn(wholeCatalogue()));
    return all;
  };
  const other = wholeCatalogue(), id = tools.withRole('network');
  for (const one of [...other.plugins, ...other.page!.tiles, ...other.page!.about]) if (one.id === id) Object.assign(one, { name: 'Example Net', called: 'Example Net' });
  const shipped = await said(wholeCatalogue());
  assert.match(shipped, /On VATSIM/);
  assert.equal(await said(other), shipped.replaceAll('VATSIM', 'Example Net'));
  const plain = await said(null);
  assert.match(plain, /On the network/);
  assert.doesNotMatch(plain, /VATSIM|undefined|\{\w+\}/);
});
