// Insights whole (H1, H4): the last flight and the sections under it, what is still today's, and the pages before the first flight.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { close, source, window, type Page } from '../../testing/dom.ts';
import { SCENARIO } from '../../oldNames.ts';
import { homeViews, landed, latest, unscored } from '../../testing/homeViews.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load, loadDebrief, loadInsights } from '../../testing/snapshots.ts';

after(close);
afterEach(() => window.history.replaceState(null, '', '/'));
const { homeOrder, leftOfToday } = await source('/src/pages/logbook/homePart.ts') as typeof import('./homePart.ts');
const text = (page: Page, of: string) => page.all(`[data-v="${of}"]`).map((e) => e.textContent!.replace(/\s+/g, ' ').trim()).join(' ');
const open = (view: ReturnType<typeof latest>, options = {}) => openLogbook({ told: load('start-recent'), insights: view, history: historyAt() }, 'Insights', options);

test('the last flight stands first, and Open debrief opens it and comes back', async () => {
  const { page, end } = await open(latest(), { debrief: async () => loadDebrief('example') });
  assert.equal(text(page, 'ins.last.head'), 'Last flight, 10 Jan, XEXB to XEXA');
  assert.match(text(page, 'ins.last.notes'), /^Went well\. Landing in your band\. ?To try\. Slow a little earlier/);
  assert.equal(page.all('[data-v="ins.last.notes"] svg').length, 0, 'no icon before a note');
  assert.equal(page.all('.wl-profile-chart__city').length, 2);
  page.click(page.find('[data-press="ins.last.open"]'));
  await settle();
  assert.deepEqual(page.asked, ['f0']);
  page.click(page.button('Done'));
  await settle(); await settle();
  assert.equal(page.find('[role="tab"][aria-selected="true"]').textContent, 'Insights');
  end();
});

const mutedNote = () => { const view = latest(); view.coaching = { ...view.coaching, muted: [{ topic: 'slowEarlier', until: null }] }; return view; };

test("the page is whole: every section in its place, and nothing of today's page", async () => {
  const { page, end } = await open(latest());
  assert.equal(page.all('.wp-app, .wl-page-logbook__rest').length, 0);
  assert.deepEqual(page.all('.wl-page-logbook h2').map((h) => h.id), ['last-flight', 'last-20', 'form', 'focus', 'next', 'passport', 'rhythm']);
  assert.equal(page.all('.wl-page-logbook__part > [data-v="ins.how"]:last-child').length, 1);
  end();
});

test("a muted note stands under them until You has it, without the frame of today's page and the rest of it", async () => {
  const { page, end } = await open(mutedNote());
  const rest = page.find('.wl-page-logbook__rest');
  assert.equal(rest.getAttribute('data-gone'), 'last last20 form focus next passport rhythm');
  assert.equal(page.all('.wl-root .wp-app, .wp-app .wl-root').length, 0);
  // What before.css takes away is there under the names it uses: a new name in today's page would show the section twice.
  for (const name of ['.ix-hero', '[aria-labelledby="strip-title"]', '[aria-labelledby="form-title"]', '[aria-labelledby="focus-title"]', '[aria-labelledby="next-title"]', '[aria-labelledby="passport-title"]', '[aria-labelledby="rhythm-title"]', '[aria-labelledby="muted-title"]', '[aria-labelledby="history-seed"]']) assert.equal(rest.querySelectorAll(name).length, 1, name);
  const order = page.all('.wl-page-insights__last, .wl-page-logbook__rest, [data-v="ins.how"]').map((e) => e.className.split(' ').at(-1) || e.getAttribute('data-v'));
  assert.deepEqual(order, ['wl-page-insights__last', 'wl-page-logbook__rest', 'ins.how']);
  assert.equal(page.all('#passport, #rhythm').length, 2);
  end();
});

for (const [name, view] of [['the new page', latest], ['a muted note', mutedNote]] as const) test(`a lost connection stands over everything, once: ${name}`, async () => {
  const { page, end } = await open(view(), { lost: true }), lines = page.all('.wl-banner, .wp-app__banner'), last = page.find('.wl-page-insights__last');
  assert.equal(lines.length, 1);
  assert.ok(lines[0].compareDocumentPosition(last) & window.Node.DOCUMENT_POSITION_FOLLOWING);
  assert.ok(lines[0].compareDocumentPosition(page.find('[role="tablist"]')) & window.Node.DOCUMENT_POSITION_FOLLOWING);
  end();
});

test('a flight on a network says so in its head, and one offline does not', async () => {
  for (const [scenario, says] of [[SCENARIO.plannedOnline, true], [SCENARIO.plannedOffline, false]] as const) {
    const view = latest();
    view.home.latest!.start = { ...view.home.latest!.start!, scenario };
    const { page, end } = await open(view);
    assert.equal(/, on [^,]+$/.test(text(page, 'ins.last.head')), says, text(page, 'ins.last.head'));
    end();
  }
});

test('the places of the sections: their order, and today\'s part goes when all have come', () => {
  assert.deepEqual(homeOrder.map((s) => s.id), ['last20', 'form', 'focus', 'next', 'passport', 'rhythm']);
  const view = latest(), muted = latest();
  muted.coaching = { ...muted.coaching, muted: [{ topic: 'slowEarlier', until: null }] };
  view.coaching = { ...view.coaching, muted: [] };
  assert.deepEqual(leftOfToday(view, () => false, () => false), ['last']);
  assert.deepEqual(leftOfToday(view, () => false, (id) => id === 'form'), ['last', 'form']);
  assert.equal(leftOfToday(view, () => false, () => true), null);
  assert.equal(leftOfToday(muted, () => false, () => true)!.includes('muted'), false, 'the muted notes stay until You has them');
  assert.equal(leftOfToday(muted, (tab) => tab === 'you', () => true), null);
  assert.equal(leftOfToday(loadInsights('none'), () => false, () => false), null);
});

test('risk 1: no run and no record that is not there', async () => {
  const view = latest();
  view.home.run = null;
  const { page, end } = await open(view);
  assert.doesNotMatch(page.find('.wl-page-insights__last').textContent!, /in a row|longest/);
  end();
});

test('risk 3: without a score there is no number and no bar', async () => {
  for (const state of ['none', 'partsOnly'] as const) {
    const { page, end } = await open(unscored(state));
    assert.match(text(page, 'ins.last.ring'), /^No landing score yet/);
    assert.equal(page.all('.wl-page-insights__last .wl-score-bar__number, .wl-page-insights__last .wl-score-bar__bar').length, 0);
    assert.doesNotMatch(text(page, 'ins.last.answers'), /Flight score ?\d/);
    end();
  }
});

test("risk 4: when the newest flight can't be read the head, its sentence and the rest of the page stand", async () => {
  const { page, end } = await open(homeViews.unread().insights as ReturnType<typeof latest>);
  assert.match(text(page, 'ins.last.head'), /^Last flight, 10 Jan/);
  assert.equal(text(page, 'ins.last.profile'), "The recording of this flight can't be read.");
  assert.equal(page.all('[data-v="ins.pass"], [data-v="ins.form"], [data-v="ins.how"]').length, 3);
  end();
});

test('risk 5: imported flights alone show their hours, the panel and the start button, and no figure of a landing', async () => {
  const { page, end } = await open(loadInsights('imported'));
  assert.match(text(page, 'ins.imported'), /hours? online before your first flight with wayPoint\. Imported history fills the calendar/);
  assert.equal(page.all('[data-v="hist.in"]').length, 1);
  assert.equal(page.all('[data-v="log.imported"] li').length, 4);
  assert.equal(page.all('[data-v="ins.g"], [data-v="ins.first"], .wl-page-insights__last, .wp-app').length, 0);
  page.click(page.button('No flights yet. Start one.'));
  await settle();
  assert.equal(page.find('.wl-nav-rail__place[aria-current="page"]').textContent, 'Fly');
  end();
});

test('risk 6: a hard landing has its word, and no tone or word of a fault', async () => {
  const { page, end } = await open(landed('hard', 1.92, 640)), hero = page.find('.wl-page-insights__last');
  assert.match(text(page, 'ins.g'), /1\.92.*hard landing/);
  assert.doesNotMatch(hero.textContent!, /damage|inspection|unsafe/i);
  assert.equal(hero.querySelectorAll('[data-tone="caution"], [data-tone="failed"], [data-tone="danger"], [data-state="failed"]').length, 0);
  end();
});

test('the first page: the sentence, one filled button, what comes when, and the offer of the history', async () => {
  const { page, end } = await open(loadInsights('none'));
  assert.match(text(page, 'ins.first'), /Nothing here yet, and that is fine.*No flights yet\. Start one\.$/);
  assert.deepEqual(page.all('.wl-page-insights__coming').map((e) => e.lastChild!.textContent), ['After your first flight', 'After 5 flights', 'After 20 flights']);
  assert.equal(page.all('[data-v="hist.offer"]').length, 1);
  assert.equal(page.all('.wp-app, .wl-page-insights__last').length, 0);
  end();
});
