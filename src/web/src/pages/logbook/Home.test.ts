// Insights whole (H1, H4): the last flight and the sections under it, and the pages before the first flight.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { close, source, window, type Page } from '../../testing/dom.ts';
import { SCENARIO } from '../../oldNames.ts';
import { homeViews, landed, latest, odd } from '../../testing/homeViews.ts';
import { goViews, onFly } from '../../testing/goViews.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load, loadDebrief, loadInsights } from '../../testing/snapshots.ts';

after(close);
afterEach(() => window.history.replaceState(null, '', '/'));
const { homeOrder } = await source('/src/pages/logbook/homePart.ts') as typeof import('./homePart.ts');
const text = (page: Page, of: string) => page.all(`[data-v="${of}"]`).map((e) => e.textContent!.replace(/\s+/g, ' ').trim()).join(' ');
const open = (view: ReturnType<typeof latest>, options = {}) => openLogbook({ told: load('start-recent'), insights: view, history: historyAt() }, 'Insights', options);

test('the last flight stands first, and Open debrief opens it and comes back', async () => {
  const { page, end } = await open(latest(), { debrief: async () => loadDebrief('example') });
  assert.equal(text(page, 'ins.last.head'), 'Last flight, 10 Jan, XEXB to XEXA, XTWN');
  assert.match(text(page, 'ins.last.notes'), /^Went well\. 1\.24 G and 150 ft\/min, a good landing\. ?To try\. Slow a little earlier/);
  assert.equal(page.all('[data-v="ins.last.notes"] svg').length, 0, 'no icon before a note');
  page.click(page.find('[data-press="ins.last.open"]'));
  await settle();
  assert.deepEqual(page.asked, ['f0']);
  page.click(page.button('Back'));
  await settle(); await settle();
  assert.equal(page.find('[role="tab"][aria-selected="true"]').textContent, 'Insights');
  end();
});

test('every time stands at its minute, and what stood out between its two, and a press says another part', async () => {
  const { page, end } = await open(latest()), svg = page.find('.wl-page-insights__last svg.wl-chart'), dots = [...svg.querySelectorAll('.wl-chart__dot')].map((d) => Number(d.getAttribute('cx')));
  // Dispatch at 0 and on stand at 185 min: everything else lies between them by its minutes.
  const near = (now: number, then: number, what: string) => assert.ok(Math.abs(now - then) < 0.6, `${what}: ${now}, not ${then}`), at = (minute: number) => dots[0] + (minute / 185) * (dots[4] - dots[0]);
  [0, 64, 78, 179, 185].forEach((m, i) => near(dots[i], at(m), `moment ${i}`));
  const [a, , b] = svg.querySelector('.wl-evening-slip__mark[data-kind="stretch"]')!.getAttribute('d')!.match(/[\d.]+/g)!.map(Number);
  near(a, at(153), 'the planned start of descent'); near(b, at(159), 'the flown one');
  assert.match(text(page, 'ins.last.profile'), /Off blocks was 15 min late\./);
  page.click(page.find('[data-press="ins.last.part"][value="air"]'));
  assert.match(text(page, 'ins.last.profile'), /Air time was 4 min less than planned\./);
  end();
});

test('risk 3: odd letters of a type are drawn as letters, and a flight without a destination has its words', async () => {
  const { page, end } = await open(odd());
  assert.equal(text(page, 'ins.last.head'), 'Last flight, 10 Jan, XEXB to no airport, <b>XTWN</b> & "Example" <i>Aircraft Type 40');
  assert.equal(page.find('[data-v="ins.last.head"]').children.length, 0);
  end();
});

test('risk 3: with a flight open there is no "Plan it"; one of the two choices stands there, and nothing without either', async () => {
  for (const [insights, told, title, presses] of [
    [goViews.ideas(), onFly(goViews.ideas()).told, 'Fly next', 3], [goViews.ideas(), load('vatsim-cruise'), 'Fly next', 0], [goViews.planned(), onFly(goViews.planned()).told, 'Before you go: XEXA to XEXC', 0],
    [{ ...goViews.planned(), flyNext: goViews.ideas().flyNext }, onFly(goViews.planned()).told, 'Before you go: XEXA to XEXC', 0], [{ ...latest(), flyNext: null }, load('start-recent'), undefined, 0],
  ] as const) {
    const { page, end } = await openLogbook({ told, insights, history: historyAt() }, 'Insights');
    assert.deepEqual([page.all('#go').map((h) => h.textContent)[0], page.all('#go').length, page.all('[data-press="ins.go.plan"]').length], [title, title ? 1 : 0, presses]);
    end();
  }
});

const mutedNote = () => { const view = latest(); view.coaching = { ...view.coaching, muted: [{ topic: 'slowEarlier', until: null }] }; return view; };

test("the page is whole: every section in its place, and nothing of today's page", async () => {
  const { page, end } = await open(latest());
  assert.deepEqual(page.all('.wl-page-logbook h2').map((h) => h.id), ['last-flight', 'focus', 'go', 'answers', 'last-20', 'form', 'rhythm']);
  assert.equal(page.all('.wl-page-logbook__part > [data-v="ins.how"]:last-child').length, 1);
  end();
});

test("a muted note stands on You, and not on the first page of Insights", async () => {
  const { page, go, end } = await open(mutedNote());
  assert.equal(page.all('[data-v="you.muted"]').length, 0);
  await go('You');
  assert.match(text(page, 'you.muted'), /^Approach speed notes ?For good ?Turn on$/);
  end();
});

for (const [name, view] of [['the new page', latest], ['a muted note', mutedNote]] as const) test(`a lost connection stands over everything, once: ${name}`, async () => {
  const { page, end } = await open(view(), { lost: true }), lines = page.all('.wl-banner'), last = page.find('.wl-page-insights__last');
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

test('the places of the sections: their order', () => {
  assert.deepEqual(homeOrder.map((s) => s.id), ['focus', 'go', 'answers', 'last20', 'form', 'rhythm']);
});

test("when the newest flight can't be read the head, its sentence and the rest of the page stand", async () => {
  const { page, end } = await open(homeViews.unread().insights as ReturnType<typeof latest>);
  assert.match(text(page, 'ins.last.head'), /^Last flight, 10 Jan/);
  assert.equal(text(page, 'ins.last.profile'), "The recording of this flight can't be read.");
  assert.equal(page.all('[data-v="ins.rhythm"], [data-v="ins.form"], [data-v="ins.how"]').length, 3);
  end();
});

test('imported flights alone show their hours, the panel and the start button, and no figure of a landing', async () => {
  const { page, end } = await open(loadInsights('imported'));
  assert.match(text(page, 'ins.imported'), /hours? online before your first flight with wayPoint\. Imported history fills the calendar/);
  assert.equal(page.all('[data-v="hist.in"]').length, 1);
  assert.equal(page.all('[data-v="log.imported"] li').length, 4);
  assert.equal(page.all('[data-v="ins.g"], [data-v="ins.first"], .wl-page-insights__last').length, 0);
  page.click(page.button('Start a flight'));
  await settle();
  assert.equal(page.find('.wl-nav-rail__place[aria-current="page"]').textContent, 'Fly');
  end();
});

test('risk 6: a hard landing has its word, and no tone or word of a fault', async () => {
  const { page, end } = await open(landed('hard', 1.92, 640)), hero = page.find('.wl-page-insights__last');
  assert.match(text(page, 'ins.last.lead'), /1\.92.*hard landing/);
  assert.doesNotMatch(hero.textContent!, /damage|inspection|unsafe/i);
  assert.equal(hero.querySelectorAll('[data-tone="caution"], [data-tone="failed"], [data-tone="danger"], [data-state="failed"]').length, 0);
  end();
});

test('the first page: the sentence, one filled button, what comes when, and the offer of the history', async () => {
  const { page, end } = await open(loadInsights('none'));
  assert.match(text(page, 'ins.first'), /Nothing here yet, and that is fine.*Start a flight$/);
  assert.deepEqual(page.all('.wl-page-insights__coming').map((e) => e.firstChild!.textContent), ['After 1 flight', 'After 10 on one type', 'After 60 on one type']);
  assert.equal(page.all('[data-v="hist.offer"]').length, 1);
  assert.equal(page.all('.wl-page-insights__last').length, 0);
  end();
});
