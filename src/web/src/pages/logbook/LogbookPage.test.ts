// The Logbook whole. The sentences by themselves are in stage/logbook.test.ts. The cases of today's insightsImported.test.ts and of the
// logbook part of insightsPages.test.ts are here for the new page; theirs stay as long as that page does.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { HistoryState, Insights, PluginCatalogue, Snapshot } from '../../state.ts';
import { act, close, document, pageTools, shownSection, source, window, type Page } from '../../testing/dom.ts';
import { openLine, tick, until } from '../../testing/line.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt, logbookViews, previewOf, twenty, type LogbookView } from '../../testing/logbookViews.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { load, loadInsights } from '../../testing/snapshots.ts';
import { newer } from '../../testing/standing.ts';

const { csvOf } = await source('/src/stage/insights/csv.ts') as typeof import('../../stage/insights/csv.ts');
const { CoreError } = await source('/src/answer.ts') as typeof import('../../answer.ts');
after(close);
afterEach(() => { pageTools.learn(wholeCatalogue()); window.history.replaceState(null, '', '/'); });
const at = (insights: LogbookView['insights'], history = historyAt(), told: Snapshot = load('start-recent')): LogbookView => ({ told, insights, history });
const main = (page: Page) => page.text('.wl-app-shell__page');
const rows = (page: Page, of = 'log.rows') => page.all(`[data-v="${of}"] li`);
const place = (page: Page) => page.find('[role="tab"][aria-selected="true"]').textContent;
const buttons = (page: Page, text: string) => page.all('button').filter((b) => b.textContent!.trim() === text);
const opened = () => new URLSearchParams(window.location.search).get('flight');
/** So many flights, the newest first. */
const many = (flights: number): Insights => { const view = twenty({ imported: null, unreadable: 0 }); return { ...view, flights, logbook: Array.from({ length: flights }, (_, i) => ({ ...view.logbook[i % 20], id: `m${i}` })) }; };
const names = { home: 'Insights', logbook: 'Flights', you: 'You', aircraft: 'Aircraft', airports: 'Airports', evenings: 'Evenings' };

// ---- The tabs and the address

test('risk 5: every tab opens as a page of its own', async () => {
  const { page, go, end } = await openLogbook(at(loadInsights('full')));
  assert.deepEqual(page.all('[role="tab"]').map((t) => t.textContent), Object.values(names));
  assert.equal(place(page), 'Flights');
  for (const name of [...Object.values(names), 'Flights']) {
    await go(name);
    assert.equal(place(page), name);
    assert.equal(page.all('.wl-app-shell').length, 1, name);
    assert.equal(page.all('.wl-nav-rail').length, 1, name);
    assert.ok(page.text('[role="tabpanel"]').length > 40, name);
    assert.equal(page.find('[role="tabpanel"]').getAttribute('aria-labelledby'), page.find('[role="tab"][aria-selected="true"]').id, name);
  }
  end();
});

test('risk 3: a part whose code does not come says so in its place, with one press; the tabs stand', async () => {
  const { tabFor } = await source('/src/pages/logbook/tab.ts') as typeof import('./tab.ts'), { again } = await source('/src/pages/around/NoPage.tsx') as typeof import('../around/NoPage.tsx');
  const entry = tabFor('you'), real = entry.load, reload = again.load;
  let loads = 0;
  entry.load = () => Promise.reject(new Error('404'));
  again.load = () => { loads++; };
  const { page, go, end } = await openLogbook(at(loadInsights('full')), 'You');
  assert.equal(page.text('[role="tabpanel"] .wl-sentence__words'), "This page can't be loaded.");
  assert.equal(place(page), 'You');
  const presses = page.all('[role="tabpanel"] button');
  assert.deepEqual(presses.map((b) => b.textContent), ['Try again']);
  page.click(presses[0]);
  assert.equal(loads, 1);
  await go('Aircraft');
  assert.equal(page.all('.wl-sentence[data-tone="failed"]').length, 0, 'the other parts open');
  end();
  Object.assign(entry, { load: real });
  again.load = reload;
});

test('risk 3: sections of Insights whose code does not come say so once, and the rest stands', async () => {
  const { homeFor } = await source('/src/pages/logbook/homePart.ts') as typeof import('./homePart.ts'), entries = (['go', 'answers'] as const).map((id) => homeFor(id)!), real = entries.map((e) => e.load);
  for (const e of entries) e.load = () => Promise.reject(new Error('404'));
  const { page, end } = await openLogbook(at(loadInsights('full')));
  page.click(page.all('[role="tab"]').find((x) => x.textContent === 'Insights')!);
  await until(() => page.all('.wl-page-logbook .wl-sentence[data-tone="failed"]').length);
  assert.deepEqual(page.all('.wl-page-logbook .wl-sentence[data-tone="failed"]').map((e) => e.textContent!.includes("This page can't be loaded.")), [true]);
  assert.equal(page.all('[role="tabpanel"] [data-press="page.again"]').length, 1);
  assert.equal(page.all('.wl-page-insights__last').length, 1);
  end();
  entries.forEach((e, i) => { e.load = real[i]; });
});

test('a newer wayPoint is named once on every tab, without a press, and not while a flight is open', async () => {
  const { page, go, end } = await openLogbook(at(loadInsights('full'), historyAt(), { ...load('start-recent'), ...newer } as Snapshot));
  for (const name of Object.values(names)) {
    await go(name);
    const lines = page.all('[data-v="update.line"]');
    assert.equal(lines.length, 1, name);
    assert.match(lines[0].textContent!, /^wayPoint .* is out$/, name);
    assert.equal(page.all('[data-press^="update."]').length, 0, name);
  }
  end();
  const flying = await openLogbook(at(loadInsights('full'), historyAt(), { ...load('vatsim-cruise'), ...newer } as Snapshot), 'Insights');
  assert.equal(flying.page.all('[data-v="update.line"]').length, 0);
  flying.end();
});

test('risk 5: each tab opens with no flight, with imported ones alone and with a few', async () => {
  for (const name of ['none', 'imported', 'one', 'four'] as const) {
    const { page, go, end } = await openLogbook(at(loadInsights(name)));
    for (const tab of Object.values(names)) { await go(tab); assert.ok(page.text('[role="tabpanel"]').length > 20, `${name}, ${tab}`); }
    end();
  }
});

test('the address holds the tab and the code, and a reload stays there', async () => {
  window.history.replaceState({ kept: 1 }, '', '/?motion=still');
  const steps = window.history.length, view = loadInsights('full'), { page, go, end } = await openLogbook(at(view));
  assert.equal(window.location.search, '?motion=still&p=logbook&tab=Flights');
  await go('You');
  assert.equal(window.location.search, '?motion=still&p=logbook&tab=You');
  await go('Aircraft');
  assert.equal(window.history.length, steps, 'no step of the browser is added');
  assert.deepEqual(window.history.state, { kept: 1 });
  page.click(page.button('Settings'));
  await settle();
  assert.equal(window.location.search, '?motion=still');
  end();
});

test('the address opens its tab, and a code that is not there opens its list', async () => {
  const view = loadInsights('full'), code = view.airports.airports[0].code, open = async (search: string) => {
    window.history.replaceState(null, '', search);
    const line = await openLine(load('start-recent'), { insights: async () => structuredClone(view), history: async () => historyAt() });
    for (let i = 0; i < 4; i++) await settle();
    return line;
  };
  for (const [key, search] of [[code, `&key=${code}`], ['XNON', '']]) {
    const { page, end } = await open(`/?motion=still&p=logbook&tab=Airports&key=${key}`);
    assert.equal(place(page), 'Airports');
    if (!search) assert.doesNotMatch(page.text('[role="tabpanel"]'), /XNON/);
    end();
  }
});

// ---- The read

test('the view is read on opening and when another flight is the newest, and a change of the tab reads nothing', async () => {
  let reads = 0, approaches = 0;
  const snapshot = load('start-recent');
  snapshot.recent = null;
  const { page, go, session, end } = await openLogbook(at('reading', historyAt(), snapshot), null, { insights: async () => { reads++; return loadInsights('full'); }, approaches: () => { approaches++; return new Promise(() => {}); } });
  assert.equal(reads, 1);
  for (const tab of Object.values(names)) await go(tab);
  assert.deepEqual([reads, approaches], [1, 0]);
  void session;
  page.update(structuredClone(snapshot));
  await settle();
  assert.equal(reads, 1);
  page.update(load('start-recent'));
  await settle();
  assert.equal(reads, 2);
  await go('Flights');
  page.update({ ...load('start-recent'), recent: [{ ...load('start-recent').recent![0], id: 'another' }] });
  await settle();
  assert.equal(reads, 3);
  end();
});

test('while it reads every tab has the ring and the rows, and a failed read says why and reads again', async () => {
  const waiting = await openLogbook(logbookViews.reading());
  for (const tab of Object.values(names)) {
    await waiting.go(tab);
    assert.match(main(waiting.page), /Reading your logbook…/, tab);
    assert.equal(waiting.page.all('.wl-page-logbook__wait').length, 4, tab);
  }
  waiting.end();

  let broken = true;
  const { page, go, end } = await openLogbook(logbookViews.unread(), null, { insights: async () => { if (broken) throw new CoreError("The core's own words.", 503, 'store-unavailable'); return loadInsights('full'); } });
  for (const tab of Object.values(names)) {
    await go(tab);
    assert.match(main(page), /wayPoint can't read your flights file\./, tab);
    assert.doesNotMatch(main(page), /were not read|own words/, 'said once');
    assert.doesNotMatch(main(page), /Reading/);
  }
  await go('Flights');
  broken = false;
  page.click(page.button('Read again'));
  await settle();
  assert.equal(page.all('[data-v="log.unread"]').length, 0);
  assert.equal(rows(page).length, Math.min(12, loadInsights('full').logbook.length));
  end();
});

test('a book that is read in part keeps the ring and is read again, and one that is worked out says how many flights are to go', async () => {
  let reads = 0;
  const parts = [twenty({ unread: 60, waiting: 80, withoutValues: 60 }), twenty({ waiting: 20, withoutValues: 1 })];
  const { page, go, end } = await openLogbook(at('reading'), null, { insights: async () => parts[Math.min(reads++, 1)] });
  assert.match(main(page), /Reading your logbook…/);
  assert.equal(rows(page).length, 0);
  for (const stop = Date.now() + 5000; reads < 2 && Date.now() < stop;) await act(async () => { await new Promise((ok) => setTimeout(ok, 50)); });
  await settle();
  assert.equal(reads, 2);
  for (const tab of Object.values(names)) {
    await go(tab);
    assert.match(page.text('[data-v="log.waiting"]'), /Working out your older flights again\..*1 flight to go\. Averages, runs and records come back when they are done\./, tab);
  }
  await go('Flights');
  assert.equal(rows(page).length, 12);
  end();
  const kept = await openLogbook(logbookViews.waiting());
  assert.match(kept.page.text('[data-v="log.waiting"]'), /214 flights to go\. What goes by the runway comes when they are done\./);
  kept.end();
});

test('a read that fails later keeps the flights that are there', async () => {
  let reads = 0;
  const { page, end } = await openLogbook(at('reading'), null, { insights: async () => { if (reads++) throw new Error('No answer.'); return twenty(); } });
  page.update({ ...load('start-recent'), recent: [{ ...load('start-recent').recent![0], id: 'another' }] });
  await settle();
  assert.match(main(page), /Your flights were not read\. ?No answer\./);
  assert.equal(rows(page).length, 12);
  end();
});

// ---- The flights

test('the landing that is chosen stands under the chart with its run, and a second press opens the page of its flight', async () => {
  const { page, end } = await openLogbook(at(twenty()));
  const say = () => page.text('[data-v="log.say"]');
  assert.equal(page.text('[data-v="log.lead"]'), 'Landing: 1.24 G.');
  assert.equal(page.find('.wl-page-logbook__part h2').id, 'last-20', 'the page begins with the landings');
  assert.equal(say(), 'Good, 150 ft/min. Soft or good 5 times in a row.');
  const line = page.find('[data-press="log.pick"]'), key = (name: string) => act(() => { line.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true })); });
  assert.equal(line.getAttribute('aria-valuetext'), '10 Jan');
  key('ArrowLeft');
  assert.equal(say(), 'Good, 185 ft/min.');
  assert.equal(opened(), null, 'choosing opens nothing');
  key('Enter');
  await settle();
  assert.equal(opened(), 'f1');
  end();
});

test('a row opens the page of its flight, a step down, and Back has the flights, how many were shown, their height and the row', async () => {
  const { page, end } = await openLogbook(at(many(100))), row = () => page.all('[data-v="log.rows"] [data-press="log.open"]')[30] as HTMLElement, scroll = () => page.find('.wl-app-shell__main');
  page.click(page.find('[data-press="log.older"]'));
  scroll().scrollTop = 640;
  row().focus();
  page.click(row());
  await until(() => page.all('[data-press="fl.back"]').length === 1);
  assert.deepEqual([opened(), page.asked], ['m30', []], 'the page of the flight, not its debrief');
  page.click(page.find('[data-press="fl.back"]'));
  await until(() => rows(page).length > 0 && scroll().scrollTop === 640);
  assert.deepEqual([place(page), rows(page).length, scroll().scrollTop], ['Flights', 72, 640]);
  assert.ok(document.activeElement === row());
  end();
});

test('of 1,000 flights 12 are drawn, 60 more with each press, and the focus goes to the first that came', async () => {
  const { page, end } = await openLogbook(at(many(1000))), more = () => page.find('[data-press="log.older"]');
  assert.equal(page.text('[data-v="log.tabs"]'), '1,000 flights');
  assert.equal(rows(page).length, 12);
  for (const [shown, first] of [[72, 12], [132, 72]]) {
    more().focus();
    page.click(more());
    assert.equal(rows(page).length, shown);
    assert.ok(document.activeElement === rows(page)[first].querySelector('button'));
  }
  end();
  const last = await openLogbook(at(many(20)));
  last.page.click(last.page.find('[data-press="log.older"]'));
  assert.deepEqual([rows(last.page).length, last.page.all('[data-press="log.older"]').length], [20, 0]);
  assert.ok(document.activeElement === rows(last.page)[12].querySelector('button'), 'also when the button goes with its press');
  last.end();
});

test('risk 3: the copy is made by its press alone, a refused one says so, and without a clipboard there is no such press', async () => {
  const view = twenty(), copied: string[] = [], give = (writeText?: (text: string) => Promise<void>) => Object.defineProperty(window.navigator, 'clipboard', { configurable: true, value: writeText && { writeText } });
  const own = Object.getOwnPropertyDescriptor(window.navigator, 'clipboard');
  try {
    give(async (text) => { copied.push(text); });
    const { page, sent, end } = await openLogbook(at(view));
    assert.deepEqual(copied, []);
    page.click(page.button('Copy as CSV'));
    await settle();
    assert.deepEqual([copied, sent], [[csvOf(view)], []]);
    assert.match(document.body.textContent!, /Copied/);
    end();
    give(() => Promise.reject(new Error('refused')));
    const refused = await openLogbook(at(view));
    refused.page.click(refused.page.button('Copy as CSV'));
    await settle();
    assert.doesNotMatch(document.body.textContent!, /Copied/);
    assert.equal(document.querySelector('.wl-toast__text')?.textContent, 'The flights were not copied.');
    refused.end();
    give();
    const phone = await openLogbook(at(view));
    assert.deepEqual([rows(phone.page).length, phone.page.all('[data-press="log.copy"]').length], [12, 0]);
    phone.end();
  } finally { if (own) Object.defineProperty(window.navigator, 'clipboard', own); else delete (window.navigator as { clipboard?: unknown }).clipboard; }
});

test('without a line the list stands alone; no flight at all has its sentence and one button to Fly', async () => {
  const one = await openLogbook(at(loadInsights('one')));
  assert.equal(one.page.all('[data-v="log.trend"], [data-v="log.lead"]').length, 0);
  assert.equal(rows(one.page).length, 1);
  one.end();
  const { page, end } = await openLogbook(at(loadInsights('none')));
  assert.match(main(page), /No flights yet\./);
  assert.match(main(page), /Start with the flying you have already done/);
  assert.equal(page.all('[data-v="log.rows"], [data-v="log.trend"], [data-v="log.how"]').length, 0);
  page.click(page.button('Start a flight'));
  await settle();
  assert.equal(page.find('.wl-nav-rail__place[aria-current="page"]').textContent, 'Fly');
  end();
});

test('a flight that can\'t be read is said, and how it is measured has the limits of the types', async () => {
  const { page, end } = await openLogbook(at(twenty()));
  assert.equal(page.text('[data-v="log.left"]'), "1 flight not read and left out.");
  page.click(page.find('[data-v="log.how"] [data-press="log.measured"]'));
  assert.match(document.body.textContent!, /No score: none of its parts could be measured\..*XTWN: hard from/);
  end();
  const none = await openLogbook(at({ ...loadInsights('none'), unreadable: 2 }));
  assert.equal(none.page.text('[data-v="log.left"]'), "2 flights not read and left out.");
  none.end();
});

test('each route has the names of its airports under it, also one that was imported', async () => {
  const { page, end } = await openLogbook(at(twenty()));
  const route = (row: HTMLElement) => [...row.querySelector('.wl-flight-list__route')!.childNodes].map((n) => n.textContent);
  assert.deepEqual(route(rows(page)[0]).slice(0, 2), ['XEXB to XEXA', 'Sampleville International to Exampleton']);
  assert.deepEqual(route(rows(page)[1]).slice(0, 2), ['XEXA to XEXC', 'Exampleton to Testford upon Example · Northern Example Regional and Intercontinental Airport']);
  assert.deepEqual(route(rows(page)[3]).slice(0, 2), ['XEXD to XEXB', 'XEXD to Sampleville International']);
  assert.deepEqual(route(rows(page, 'log.imported')[0]), ['XEXA to XEXB, filed', 'Exampleton to Sampleville International', 'Imported from VATSIM']);
  end();
});

// ---- What was brought in

test('risk 6: imported flights alone: their rows and the panel, no line, no figure of a landing, then the button to Fly', async () => {
  const { page, end } = await openLogbook(at(loadInsights('imported')));
  const drawn = rows(page, 'log.imported');
  assert.equal(drawn.length, 4);
  for (const row of drawn) { assert.match(row.textContent!, /Imported from VATSIM/); assert.doesNotMatch(row.textContent!, / G\b|ft\/min|Score|Not recorded/); assert.equal(row.querySelector('button'), null); }
  assert.equal(page.all('[data-v="log.trend"], [data-v="log.lead"], [data-v="log.rows"], [data-v="log.say"]').length, 0);
  assert.match(main(page), /Your VATSIM history is in.*Brought in at 09:00Z\..*1 session has no flight plan, so no route\..*Start a flight$/);
  end();
});

test('with flights the imported ones stand apart, and without an import nothing names one', async () => {
  const { page, end } = await openLogbook(at(loadInsights('full-imported')));
  assert.equal(rows(page, 'log.imported').length, 3);
  assert.equal(page.all('[data-v="log.rows"] [data-v="log.imported"]').length, 0);
  assert.match(main(page), /1 more is a flight wayPoint recorded; it counts there, once\./);
  end();
  const without = await openLogbook(at(loadInsights('full')));
  assert.equal(without.page.all('[data-v="log.imported"], [data-v="hist.in"]').length, 0);
  assert.match(without.page.all('.wl-page-logbook__part > *').at(-2)!.textContent!, /^Start with the flying you have already done/);
  without.end();
});

test('the imported rows come 50 at a time', async () => {
  const view = loadInsights('imported');
  view.imported!.rows = Array.from({ length: 120 }, () => view.imported!.rows[0]);
  const { page, end } = await openLogbook(at(view));
  assert.equal(rows(page, 'log.imported').length, 50);
  page.click(page.button('Show more'));
  assert.equal(rows(page, 'log.imported').length, 100);
  page.click(page.button('Show more'));
  assert.equal(rows(page, 'log.imported').length, 120);
  assert.equal(buttons(page, 'Show more').length, 0);
  end();
});

test('risk 2: it is taken out after a question that names how much, once, and the recorded flights stay', async () => {
  let reads = 0;
  const before = loadInsights('full-imported'), afterwards = { ...structuredClone(before), imported: null };
  const { page, sent, end } = await openLogbook(at('reading'), null, { insights: async () => structuredClone(reads++ ? afterwards : before) });
  const recorded = rows(page).map((r) => r.textContent), { sessions, alsoRecorded } = before.imported!;
  const dialog = () => document.querySelector<HTMLElement>('[role="dialog"], [role="alertdialog"]');
  page.click(page.button('Remove the imported history'));
  assert.ok(dialog()!.textContent!.includes(`It takes out everything brought in: ${sessions} sessions, and ${alsoRecorded} of ${alsoRecorded === 1 ? 'a flight' : 'flights'} wayPoint recorded too. The flights wayPoint recorded stay.`));
  const of = (press: string) => dialog()!.querySelector<HTMLButtonElement>(`[data-press="${press}"]`)!;
  assert.doesNotMatch(of('hist.remove').className, /filled/);
  page.click(of('hist.keep'));
  assert.equal(dialog(), null);
  assert.equal(sent.length, 0, 'one press takes nothing out');
  page.click(page.button('Remove the imported history'));
  const remove = of('hist.remove');
  page.click(remove);
  page.click(remove);
  await tick();
  assert.deepEqual(sent.map((s) => s.url), ['/api/history/remove']);
  // While it is on its way the question can't be asked again.
  page.all('[data-press="hist.ask"], [data-press="hist.read"]').forEach((b) => page.click(b));
  assert.equal(dialog(), null);
  assert.equal(sent.length, 1);
  await sent[0].answer(historyAt());
  await settle();
  assert.equal(reads, 2);
  assert.deepEqual(rows(page).map((r) => r.textContent), recorded);
  assert.equal(rows(page, 'log.imported').length, 0);
  assert.match(main(page), /Start with the flying you have already done/);
  end();
});

test('risk 3: looking sends nothing, the presses use the four routes of today, and the ID is not drawn', async () => {
  const idle = await openLogbook(at(twenty({ imported: null })));
  for (const tab of [...Object.values(names), 'Flights']) await idle.go(tab);
  assert.deepEqual(idle.sent, []);
  const { page, sent } = idle;
  page.click(page.button('See what VATSIM has'));
  page.all('[data-press="hist.read"]').forEach((b) => page.click(b));
  await tick();
  assert.deepEqual(sent.map((s) => [s.url, s.body]), [['/api/history/read', null]], 'a second press is dropped');
  await sent[0].answer(historyAt({ state: 'reading', read: 120, total: 300 }));
  await settle();
  assert.match(page.text('[data-act="act.history"]'), /Reading your VATSIM history\..*120 of 300 sessions/);
  assert.doesNotMatch(page.text('[data-act="act.history"] [role="status"]'), /120/, 'the count is not read out at each step');
  page.click(page.button('Stop'));
  await tick();
  assert.equal(sent[1].url, '/api/history/drop');
  await sent[1].answer(historyAt());
  await settle();
  page.button('See what VATSIM has');
  idle.end();

  let reads = 0;
  const preview = await openLogbook(at('reading', historyAt({ state: 'preview', preview: previewOf() })), null, { insights: async () => structuredClone(reads++ ? loadInsights('full-imported') : loadInsights('full')) });
  assert.match(main(preview.page), /Preview: what VATSIM has.*Bring in my VATSIM history ?Not now ?How this is measured$/);
  preview.page.click(preview.page.button('Bring in my VATSIM history'));
  await tick();
  assert.deepEqual(preview.sent.map((s) => [s.url, s.body]), [['/api/history/bring-in', { preview: 's1' }]]);
  await preview.sent[0].answer(historyAt({ added: 214 }));
  await settle();
  assert.equal(reads, 2);
  assert.match(main(preview.page), /Your VATSIM history is in/);
  preview.end();

  const told = load('start-recent'), without = await openLogbook(at(twenty({ imported: null }), historyAt({ hasId: false }), told));
  assert.match(main(without.page), /It needs your VATSIM ID\./);
  assert.equal(buttons(without.page, 'See what VATSIM has').length, 0);
  without.page.click(without.page.find('[data-press="hist.id"]'));
  await until(() => shownSection(without.page) === 'Accounts');
  assert.equal(without.page.find('.wl-nav-rail__place[aria-current="page"]').textContent, 'Settings');
  assert.equal(shownSection(without.page), 'Accounts');
  assert.deepEqual(without.sent, []);
  without.end();
});

test('a refused press says why, a failed read can be tried again, and bringing in again shows its read in the panel', async () => {
  const refused = await openLogbook(at(twenty({ imported: null }), historyAt({ state: 'preview', preview: previewOf() })));
  refused.page.click(refused.page.button('Bring in my VATSIM history'));
  await tick();
  await refused.sent[0].answer({ error: { message: 'That preview is no longer current. Nothing was brought in: look again.', code: 'history-changed' } }, 409);
  await settle();
  assert.match(main(refused.page), /no longer current/);
  refused.end();
  const failed = await openLogbook(at(twenty({ imported: null }), historyAt({ state: 'failed', problem: "The network didn't answer." })));
  assert.match(main(failed.page), /The network didn't answer\./);
  failed.page.click(failed.page.button('Read again'));
  await tick();
  assert.equal(failed.sent[0].url, '/api/history/read');
  failed.end();
  const again = await openLogbook(at(loadInsights('imported')));
  again.page.click(again.page.button('Bring in again'));
  await tick();
  await again.sent[0].answer(historyAt({ state: 'reading', read: 1 }));
  await settle();
  assert.match(again.page.text('[data-v="hist.in"]'), /Your VATSIM history is in.*Reading your VATSIM history\..*1 session/);
  again.page.button('Stop');
  again.end();
});

test('on a phone the presses of today are there', async () => {
  for (const [view, press] of [[logbookViews.preview(), 'hist.bring'], [logbookViews.network(), 'hist.drop'], [logbookViews.none(), 'hist.read'], [logbookViews.imported(), 'hist.ask']] as [LogbookView, string][]) {
    const { page, end } = await openLogbook(view, null, { lock: { here: 'device' } });
    assert.equal((page.find(`[data-press="${press}"]`) as HTMLButtonElement).disabled, false, press);
    end();
  }
});

test('how the imported history was measured says what counts and what does not', async () => {
  const { page, end } = await openLogbook(at(loadInsights('imported')));
  page.click(page.find('[data-v="hist.in"] [data-press="log.measured"]'));
  const said = document.querySelector('[role="dialog"]')!.textContent!;
  for (const words of ["VATSIM's public history", 'time connected, not block time', 'overlap by half of either and callsign or route agrees', 'If that is not clear, the session counts as a flight of its own', 'from the flight plan', 'never used for landing or fuel notes']) assert.ok(said.includes(words), words);
  end();
});

// ---- The names

const networkCalled = (name: string): PluginCatalogue => {
  const said = wholeCatalogue(), id = pageTools.withRole('network');
  for (const one of [...said.plugins, ...said.page!.tiles, ...said.page!.about]) if (one.id === id) Object.assign(one, { name, called: name });
  return said;
};
async function namesIn(catalogue: PluginCatalogue | null) {
  const views: [Insights, HistoryState][] = [[loadInsights('none'), historyAt()], [loadInsights('none'), historyAt({ hasId: false })], [loadInsights('imported'), historyAt()], [loadInsights('full'), historyAt({ state: 'preview', preview: previewOf({ pilotHours: null }) })], [loadInsights('full'), historyAt({ state: 'reading', read: 1 })]];
  let all = '';
  const presses: string[][] = [];
  for (const [view, history] of views) {
    const told = at(view, history), first = openLogbook(told);
    const { page, end } = await first;
    act(() => pageTools.learn(catalogue));
    page.update(structuredClone(told.told));
    await settle();
    all += `${main(page)}\n`;
    presses.push(page.all('.wl-page-logbook__part [data-press]').map((e) => e.dataset.press!));
    assert.equal(document.querySelectorAll('img[onerror]').length, 0);
    end();
    pageTools.learn(wholeCatalogue());
  }
  return { all, presses };
}
test('risk 7: the network has the name the catalogue gives it, and the plain word without one', async () => {
  const shipped = await namesIn(wholeCatalogue());
  assert.match(shipped.all, /See what VATSIM has/);
  const invented = await namesIn(networkCalled('Example Net'));
  assert.equal(invented.all, shipped.all.replaceAll('VATSIM', 'Example Net'));
  assert.deepEqual(invented.presses, shipped.presses);
  const asText = await namesIn(networkCalled('<img onerror=alert(1)>'));
  assert.match(asText.all, /See what <img onerror=alert\(1\)> has/);
  const lacking = wholeCatalogue(), id = pageTools.withRole('network');
  lacking.plugins = lacking.plugins.filter((p) => p.id !== id);
  lacking.page!.tiles = lacking.page!.tiles.filter((p) => p.id !== id);
  lacking.page!.about = lacking.page!.about.filter((p) => p.id !== id);
  for (const [what, catalogue] of [['none', null], ['empty', { ...wholeCatalogue(), plugins: [], page: { ...wholeCatalogue().page!, tiles: [], about: [] } }], ['lacking', lacking]] as [string, PluginCatalogue | null][]) {
    const { all, presses } = await namesIn(catalogue);
    assert.doesNotMatch(all, /VATSIM|undefined|\{\w+\}|(your|my) the /i, what);
    assert.match(all, /See what the network has/, what);
    assert.match(all, /Your network history is in/, what);
    assert.deepEqual(presses, shipped.presses, what);
  }
});
