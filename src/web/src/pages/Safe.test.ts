// A fault in one part of a page: the rest of the page stands, the pilot reads that the part can't be shown, and wayPoint's log is told
// names alone. Each part is broken here by its own code, as the build would bring it.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { PageFault } from '../fault.ts';
import { close, document, source, window, type Page } from '../testing/dom.ts';
import { answered, answerOf } from '../testing/answerViews.ts';
import { openAnswer } from '../testing/answerPages.ts';
import { openLine } from '../testing/line.ts';
import { openLogbook, settle } from '../testing/logbook.ts';
import { historyAt } from '../testing/logbookViews.ts';
import { load, loadInsights } from '../testing/snapshots.ts';
import type { Part } from './registry.ts';

const { faultOf } = await source('/src/fault.ts') as typeof import('../fault.ts');
const { parts } = await source('/src/pages/logbook/tab.ts') as typeof import('./logbook/tab.ts');
const { homeOrder, homeFor } = await source('/src/pages/logbook/homePart.ts') as typeof import('./logbook/homePart.ts');
const { answerParts } = await source('/src/pages/logbook/answerPart.ts') as typeof import('./logbook/answerPart.ts');
const { pages, around } = await source('/src/pages/registry.ts') as typeof import('./registry.ts');
after(close);

const SECRET = 'XAMPLE1 from XEXA', PART = "This part can't be shown.", PAGE = "This page can't be shown.";
const mend: (() => void)[] = [], seen: string[] = [], told: PageFault[] = [];
window.addEventListener('error', (e: ErrorEvent) => { seen.push(e.error?.message); e.preventDefault(); });
/** Its code comes, and throws with the words of a flight when it is drawn. */
function broken(...of: Part<never>[]) {
  for (const entry of of) {
    const real = entry.load;
    entry.load = async () => ({ default: () => { throw new TypeError(`${SECRET} is not a function`); } });
    mend.push(() => { entry.load = real; });
  }
}
// React writes each fault to the console: only that is kept quiet.
const { error } = console;
console.error = () => {};
after(() => { console.error = error; });
afterEach(() => { mend.splice(0).forEach((back) => back()); seen.length = told.length = 0; window.history.replaceState(null, '', '/'); });
const fault = (one: PageFault) => { told.push(one); };
const book = () => ({ told: load('start-recent'), insights: loadInsights('full'), history: historyAt() });
const says = (page: Page, text: string) => page.all('.wl-sentence__words').filter((e) => e.textContent === text).length;
/** The places and, in the Logbook, the tabs. */
const stands = (page: Page, tabs = 6) => { assert.equal(page.all('.wl-nav-rail').length, 1); assert.equal(page.all('[role="tab"]').length, tabs); };

test('a part of Insights that throws leaves the rest of the page, and wayPoint is told names and nothing of a flight', async () => {
  for (const { id } of homeOrder) {
    const entry = homeFor(id)!;
    broken(entry);
    const { page, end } = await openLogbook(book(), 'Insights', { fault });
    for (let i = 0; i < 4 && !told.length; i++) await settle();
    stands(page);
    assert.equal(says(page, PART), 1, id);
    assert.equal(page.all('.wl-page-insights__last').length, 1, id);
    assert.ok(page.all('[role="tabpanel"] h2').length > 1, `${id}: the other parts`);
    // Tried again with each read: wayPoint writes the same one once.
    assert.deepEqual([...new Set(told.map((t) => `${t.part} ${t.kind}`))], [`home.${id} TypeError`]);
    assert.ok(!JSON.stringify(told).includes('XAMPLE1') && !JSON.stringify(told).includes('XEXA'));
    await settle();
    assert.deepEqual([...new Set(seen)], [`${SECRET} is not a function`], 'and it is an error of the page still');
    end();
    mend.splice(0).forEach((back) => back());
    seen.length = told.length = 0;
  }
});

test('a tab of the Logbook that throws leaves the tabs, and opens again with another read', async () => {
  broken(parts.find((p) => p.id === 'you')!);
  const { page, go, end } = await openLogbook(book(), 'You', { fault });
  stands(page);
  assert.equal(says(page, PART), 1);
  assert.deepEqual(told.map((t) => t.part), ['logbook.you']);
  await go('Aircraft');
  assert.equal(says(page, PART), 0);
  assert.ok(page.text('[role="tabpanel"]').length > 40);
  end();
});

test('the content of a question that throws leaves its title and the way back', async () => {
  const insights = answered(loadInsights('full')), entry = answerParts.find((p) => p.id === 'landing')!, answerPage = (async () => ({ ...answerOf(insights, 'landing'), page: {} })) as never;
  broken(entry);
  const { page, end } = await openAnswer({ insights, id: 'landing', page: 'there' }, { fault, answerPage }, [entry]);
  stands(page);
  assert.ok(page.text('#answer').length > 0);
  assert.equal(page.all('[data-press="ins.answer.back"]').length, 1);
  assert.equal(says(page, PART), 1);
  assert.deepEqual(told.map((t) => t.part), ['answer.landing']);
  end();
});

test('a page that throws leaves the places and the head, and one press loads it anew', async () => {
  broken(pages.find((p) => p.id === 'logbook')!);
  const { page, end } = await openLine(load('start-recent'), { fault });
  page.click(page.button('Logbook'));
  for (let i = 0; i < 4; i++) await settle();
  stands(page, 0);
  assert.equal(says(page, PAGE), 1);
  assert.equal(page.all('[data-press="page.again"]').length, 1);
  assert.deepEqual(told.map((t) => t.part), ['page.logbook']);
  page.click(page.button('Settings'));
  for (let i = 0; i < 4; i++) await settle();
  assert.equal(says(page, PAGE), 0);
  end();
});

test('what lies over a page throws: the page stands, and it is said over it', async () => {
  broken(...around);
  const { page, end } = await openLine(load('vatsim-cruise'), { fault });
  await settle();
  assert.equal(page.all('.wl-app-shell').length, 1);
  assert.ok([...document.querySelectorAll('.wl-toast__text')].some((e) => e.textContent === PART));
  assert.deepEqual(told.map((t) => t.part), around.map((a) => `around.${a.id}`));
  end();
});

test('what is read out of a fall stands on the page before it, empty, and is filled', async () => {
  const region = (where: string, role: string) => [...document.querySelectorAll(`${where}[role="${role}"]`)].filter((e) => e.textContent === '');
  let fall = () => {};
  const [over] = around, real = over.load;
  over.load = () => new Promise((_, no) => { fall = () => no(new TypeError(SECRET)); }).catch(() => ({ default: () => { throw new TypeError(SECRET); } })) as never;
  mend.push(() => { over.load = real; });
  const told = load('start-recent'), { page, end } = await openLine(told, { fault });
  const toasts = region('[data-message]', 'status'), alerts = region('p.wl-said', 'alert');
  assert.equal(alerts.length, 1);
  fall();
  for (let i = 0; i < 4; i++) await settle();
  assert.equal(toasts.filter((e) => e.isConnected && e.textContent!.includes(PART)).length, 1);
  assert.equal(alerts[0].textContent, '');
  page.update({ ...told, closing: { state: 'left' } } as never);
  await settle();
  assert.equal(page.all('.wl-banner[data-v="page.part"]').length, 1);
  assert.ok(alerts[0].isConnected);
  assert.equal(alerts[0].textContent, PART);
  end();
});

test('where nobody takes the fault, as in the tests and the gallery, it is a failure', async () => {
  broken(homeFor('answers')!);
  await assert.rejects(async () => { const { end } = await openLogbook(book(), 'Insights'); for (let i = 0; i < 4; i++) await settle(); end(); }, new RegExp(SECRET));
});

test('the place of a fault is a file of the build and never its words', () => {
  const thrown = (stack: string, name = 'TypeError') => Object.assign(new Error(SECRET), { name, stack });
  assert.deepEqual(faultOf('flight.score', thrown(`TypeError: ${SECRET}\n    at Score (http://localhost:5000/assets/Flight-Ab1_x.js:12:345)\n    at Pe (http://localhost:5000/assets/index-Z.js:1:2)`)),
    { part: 'flight.score', kind: 'TypeError', at: 'Flight-Ab1_x.js:12:345' });
  assert.deepEqual(faultOf('sky', thrown(`Error: /${SECRET}.js:1:1`, SECRET)), { part: 'sky', kind: 'Error', at: null });
  assert.deepEqual(faultOf('sky', SECRET), { part: 'sky', kind: 'Error', at: null });
});
