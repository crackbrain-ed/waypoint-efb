// The tab Evenings in the page (H9): its parts, that nothing of it reads as a score, and what stands there with few evenings or none.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { eveningCases, eveningsViews } from '../../testing/eveningsViews.ts';
import { settle } from '../../testing/logbook.ts';
import { openTwo } from '../../testing/eveningPages.ts';
import { openEvenings } from '../../testing/openBook.ts';
import { act, close, window, type Page } from '../../testing/dom.ts';

after(close);
afterEach(() => window.history.replaceState(null, '', '/'));
const part = (page: Page, id: string) => page.text(`[aria-labelledby="${id}"]`).replace(/\s+/g, ' ');
const heads = (page: Page) => page.all('.wl-page-logbook__part h2').map((h) => h.textContent);

test('H9.1: the tab has every part, each with how it is measured, and nothing of the page before', async () => {
  const { page, end } = await openEvenings(eveningsViews.full());
  assert.deepEqual(heads(page), ['24 min from Dispatch to off blocks', 'Last evening', 'Dispatch to off blocks, last 20', 'What the checks caught', 'Your rhythm']);
  assert.equal(page.all('.wl-page-logbook__part [data-press="log.measured"]').length, 3);
  assert.match(window.location.search, /p=logbook&tab=Evenings$/);
  assert.equal(page.all('.wl-page-insights-evenings__catch').length, 4);
  end();
});

test('risk 1: the time is no score: it says so, and has neither a tone nor a giant figure', async () => {
  for (const name of ['full', 'services', 'new plans', 'four'] as const) {
    const { page, end } = await openEvenings(eveningsViews[name]()), all = '.wl-page-logbook__part ';
    assert.match(part(page, 'evening-bars'), /A fact about your evenings, not part of any score\./, name);
    assert.deepEqual([...new Set(page.all(`${all}[data-tone]`).map((e) => e.dataset.tone))], name === 'four' ? [] : ['muted'], name);
    assert.equal(page.all(`${all}.wl-lead-value, ${all}.wl-sentence, ${all}[data-look="bar-hollow"], ${all}[data-sign="out"]`).length, 0, name);
    end();
  }
  for (const [name, make] of Object.entries(eveningCases)) {
    const { page, end } = await openTwo(make()), all = '.wl-page-insights__section ';
    assert.match(part(page, 'evening'), /A fact about your evenings, not part of any score\./, name);
    assert.equal(page.all(`${all}[data-tone], ${all}.wl-lead-value, ${all}.wl-sentence, ${all}[data-look="bar-hollow"], ${all}[data-sign="out"]`).length, 0, name);
    end();
  }
});

test('risk 2: without a step the words of the kind stand on the line and in its table', async () => {
  const { page, end } = await openEvenings(eveningsViews['without names']()), text = part(page, 'evening');
  assert.match(text, /A wayPoint step/);
  assert.doesNotMatch(text, /\b(Book|Plan|File)\b/);
  end();
  const named = await openEvenings(eveningsViews.full());
  assert.deepEqual(named.page.all('[data-v="ev.last"] tbody th').map((c) => c.textContent), ['Book', 'Plan', 'File', 'Waiting for a tool', 'Your own time', 'Waiting for a tool', 'Not told apart']);
  named.end();
});

test('a point says its evening, opens its flight, and is still chosen on the way back', async () => {
  const { page, end } = await openEvenings(eveningsViews.full(), { flightPage: () => new Promise<never>(() => {}) }), chart = () => page.find('[data-press="ev.dots.pick"]');
  assert.match(part(page, 'evening-bars'), /9 Jan, XQAB to XQAA: 24 min, the middle of the last 5 is 24 min\./);
  act(() => { chart().dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true })); });
  const said = page.text('[data-v="ev.bars"] [role="status"]'), id = eveningsViews.full().evenings.bars.at(-2)!.id;
  assert.match(said, /: 23 min/);
  page.click(page.find('[data-press="ev.dots.open"]'));
  await settle();
  assert.equal(new URLSearchParams(window.location.search).get('flight'), id);
  window.history.back();
  for (const until = Date.now() + 20_000; Date.now() < until && !page.all('[data-press="ev.dots.pick"]').length;) await settle();
  assert.equal(page.text('[data-v="ev.bars"] [role="status"]'), said);
  end();
});

test('few evenings and none: the sentences of today, and no chart', async () => {
  for (const [name, line] of [['four', true], ['one', true], ['no evening', false]] as const) {
    const { page, end } = await openEvenings(eveningsViews[name]());
    assert.match(part(page, 'evening-bars'), /A trend starts with your fifth flight and two evenings that can be told\./, name);
    assert.equal(page.all('[data-v="ev.bars"] .wl-chart').length, 0, name);
    assert.equal(page.all('[data-v="ev.last"] .wl-chart').length, line ? 1 : 0, name);
    assert.match(part(page, 'caught'), /Last 30 days: nothing to report\./, name);
    assert.equal(heads(page).includes('Your rhythm'), name === 'no evening', name);
    if (!line) assert.match(part(page, 'evening'), /No flight from Dispatch to off blocks yet\./);
    end();
  }
});

test('no flight and only brought-in ones have the words of today and the way to begin', async () => {
  for (const name of ['none', 'imported'] as const) {
    const { page, end } = await openEvenings(eveningsViews[name]());
    assert.match(page.text('[data-v="log.empty"]'), /^Nothing here yet, and that is fine\./, name);
    assert.equal(page.all('[data-press="log.start"]').length, 1, name);
    assert.equal(heads(page).length, 0, name);
    end();
  }
});

test('the note of a check is text and nothing else, and flights that cannot be read are counted', async () => {
  const view = eveningsViews.full(), note = '<img src=x onerror=alert(1)>';
  view.evenings.caught.items[0].note = note;
  view.unreadable = 2;
  const { page, end } = await openEvenings(view);
  assert.equal(page.all('.wl-page-logbook__part img').length, 0);
  assert.ok(part(page, 'caught').includes(note));
  assert.equal(page.text('[data-v="log.left"]'), "2 flights can't be read and are left out.");
  end();
});
