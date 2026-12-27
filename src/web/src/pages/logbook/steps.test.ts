// The steps down in the Logbook and back (E0): what an address opens, what Back does, and what a state of the browser's history is trusted with.
// The pages that are not made yet are stood in for by parts of the test.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { useState } from 'react';
import { act, close, createElement, document, source, window, type Page } from '../../testing/dom.ts';
import { airlineLists } from '../../testing/beforeViews.ts';
import { goViews } from '../../testing/goViews.ts';
import { openLine } from '../../testing/line.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load, loadDebrief, loadInsights } from '../../testing/snapshots.ts';
import type { TabEntry, TabProps } from './tab.ts';

// wayPoint's own window tells the page that a notification was pressed.
const told: ((e: { data: unknown }) => void)[] = [];
Object.assign(globalThis, { chrome: { webview: { addEventListener: (_: string, f: (e: { data: unknown }) => void) => { told.push(f); }, removeEventListener: (_: string, f: (e: { data: unknown }) => void) => { told.splice(told.indexOf(f), 1); } } } });
const { parts } = await source('/src/pages/logbook/tab.ts') as typeof import('./tab.ts'), made = [...parts];
const { useKept, useReading } = await source('/src/pages/logbook/useKept.ts') as typeof import('./useKept.ts');
const { answerSay } = await source('/src/stage/insights/answers.ts') as typeof import('../../stage/insights/answers.ts');
const { questions } = await source('/src/book.ts') as typeof import('../../book.ts');
let end = () => {};
after(close);
afterEach(async () => { end(); end = () => {}; parts.splice(0, parts.length, ...made); await settle(); window.history.replaceState(null, '', '/'); });

const view = loadInsights('full'), core = { insights: async () => structuredClone(view), history: async () => historyAt(), debrief: async () => loadDebrief('example') };
const STABLE = answerSay(view.answers.answers.find((a) => a.id === 'stable')!, view);
const place = (page: Page) => page.find('[role="tab"][aria-selected="true"]').textContent, rail = (page: Page) => page.find('.wl-nav-rail__place[aria-current="page"]').textContent;
const title = (page: Page) => page.text('#logbook-part h2'), main = (page: Page) => page.find('main'), search = () => window.location.search;
const depth = () => (window.history.state as { waypointPlace?: { depth: number } } | null)?.waypointPlace?.depth ?? 0;
/** The browser tells its step a little later, and the code of a part comes when it is first shown. */
const waits = () => !!document.querySelector('.wl-page-logbook__wait, [role="tabpanel"]:empty, .wl-page-logbook > :empty');
const long = async () => { for (let i = 0; i < 6; i++) await settle(); for (const by = Date.now() + 20_000; Date.now() < by && waits();) await settle(); };
const press = async (page: Page, name: string) => { const button = page.find(`[data-press="test.${name}"]`); button.focus(); page.click(button); await long(); };
const tab = async (page: Page, name: string) => { page.click(page.all('[role="tab"]').find((t) => t.textContent === name)!); await long(); };
const go = async (by: number) => { await act(async () => { window.history.go(by); }); await long(); };

/** A page under a tab: a choice, the ways further down, and what a page may ask of the Logbook. */
const Stand = ({ sub, from, up, down, network, open }: TabProps) => {
  const [chosen, choose] = useKept('chosen', 'none'), button = (name: string, onClick: () => void, text = name) => createElement('button', { type: 'button', key: name, 'data-press': `test.${name}`, onClick }, text);
  return createElement('div', {}, createElement('h2', { tabIndex: -1 }, sub.q ?? sub.flight ?? sub.set ?? sub.page), createElement('p', { id: 'from' }, JSON.stringify(from)),
    button('choose', () => choose('second'), chosen), button('up', up), button('flight', () => down({ tab: 'logbook', flight: 'f-1' })), button('set', () => down({ tab: 'logbook', set: 'type=XTWN;word=a%3Bb' })),
    button('goal', () => down({ tab: 'home', page: 'goal' })), button('year', () => down({ tab: 'you', page: 'year' })), button('long', () => down({ tab: 'logbook', set: 'x'.repeat(401) })), button('network', network), button('debrief', () => open('f1')));
};
const make = (...ids: TabEntry['id'][]) => { for (const id of ids) parts.push({ id, load: async () => ({ default: Stand }) }); };
/** Every page is made, that of a question too. */
const makeAll = () => { parts.splice(0, parts.length, ...parts.filter((e) => e.id !== 'answer' && !['flight', 'set', 'goal'].includes(e.id))); make('answer', 'flight', 'set', 'goal', 'year'); };

/** The page as a reload opens it, at the address and the state that are there. */
async function reload() {
  end();
  const line = await openLine(load('start-recent'), core);
  end = line.end;
  await long();
  return line.page;
}
const openAt = (at: string, state: unknown = null) => { window.history.replaceState(state, '', at); return reload(); };
/** Something from before wayPoint, then the question "stable" by its press on Flights. */
async function openStable() {
  // One page at a time hears the browser's steps.
  end();
  window.history.replaceState({ before: 1 }, '', '/');
  window.history.pushState(null, '', '/');
  const line = await openLogbook({ told: load('start-recent'), insights: view, history: historyAt() }, null, { debrief: core.debrief }), { page } = line, by = page.find('[data-press="ins.20.depth"]');
  end = line.end;
  main(page).scrollTop = 120;
  by.focus();
  page.click(by);
  await long();
  return page;
}
/** No step of wayPoint is left: Back does what it did before the first of them. */
async function noneLeft(say: string) {
  assert.equal(depth(), 0, say);
  await go(-1);
  assert.deepEqual(window.history.state, { before: 1 }, say);
  end();
  end = () => {};
}

test('risk 1: every address of 1.0.14 opens what it opened', async () => {
  const type = view.types[0].key, airport = view.airports.airports[0].code;
  for (const [at, name, there] of [
    ['', 'Flights', '[data-v="log.rows"]'], ['&tab=Flights', 'Flights', '[data-v="log.rows"]'], ['&tab=nothing', 'Flights', '[data-v="log.rows"]'], ['&tab=Insights', 'Insights', '#last-flight'], ['&tab=Approach', 'Insights', '#answer'],
    ['&tab=You', 'You', '#you'], ['&tab=Aircraft', 'Aircraft', '[data-v="ac.types"]'], [`&tab=Aircraft&key=${type}`, 'Aircraft', '#one-type'], ['&tab=Airports', 'Airports', '[data-v="ap.list"]'],
    [`&tab=Airports&key=${airport}`, 'Airports', '#one-airport'], ['&tab=Evenings', 'Evenings', '[data-v="ev.bars"]'],
  ]) {
    const page = await openAt(`/?motion=still&p=logbook${at}`);
    assert.equal(place(page), name, at);
    assert.equal(page.all(there).length, 1, `${at}: ${there}`);
    assert.match(search(), /^\?motion=still&p=logbook&tab=/);
  }
});

test('E0.5, E4.4: until its page is made, or while its question has no answer, an address opens its tab, whole and without a word of a fault, and a press makes no step', async () => {
  for (const id of ['flight', 'set']) parts.splice(parts.findIndex((e) => e.id === id), 1);
  for (const [at, name] of [...questions.filter((q) => view.answers.answers.find((a) => a.id === q)!.state !== 'answered').map((q) => [`tab=Insights&q=${q}`, 'Insights']), ['tab=Flights&flight=f-1', 'Flights'], ['tab=Flights&set=type%3DXTWN', 'Flights']]) {
    const page = await openAt(`/?p=logbook&${at}`);
    assert.equal(place(page), name, at);
    assert.equal(page.all(name === 'Insights' ? '#last-flight' : '[data-v="log.rows"]').length, 1, at);
    assert.equal(page.all('#logbook-part [data-tone="failed"]').length, 0, at);
  }
  makeAll();
  parts.splice(parts.findIndex((e) => e.id === 'flight'), 1);
  const page = await openAt('/?p=logbook&tab=Insights&q=plan'), steps = window.history.length;
  await press(page, 'flight');
  assert.deepEqual([place(page), window.history.length, search()], ['Flights', steps, '?p=logbook&tab=Flights']);
});

test('E0.1: a page that is made has its address, and its way back is its tab, without a step', async () => {
  makeAll();
  for (const [at, says, name] of [['tab=Insights&q=plan', 'plan', 'Insights'], ['tab=Flights&flight=f-1', 'f-1', 'Flights'], ['tab=Flights&set=type%3DXTWN%3Bword%3Da%253Bb', 'type=XTWN;word=a%3Bb', 'Flights']]) {
    const page = await openAt(`/?p=logbook&${at}`), steps = window.history.length;
    assert.deepEqual([title(page), place(page), search()], [says, name, `?p=logbook&${at}`]);
    await press(page, 'up');
    assert.deepEqual([page.all('[data-press="test.up"]').length, place(page), search(), window.history.length], [0, name, `?p=logbook&tab=${name}`, steps]);
  }
  const page = await openAt('/?motion=still&p=logbook&tab=Insights&q=plan');
  page.click(page.button('Settings'));
  await long();
  assert.equal(search(), '?motion=still', 'left with the page');
});

test('risk 2: Approach in depth is a step: the focus goes to its title, and Back restores the page, its height and the focus', async () => {
  const page = await openStable();
  assert.deepEqual([place(page), title(page), search(), depth()], ['Insights', STABLE, '?p=logbook&tab=Insights&q=stable', 1]);
  assert.ok(document.activeElement === page.find('#answer'));
  assert.equal(main(page).scrollTop, 0);
  await go(-1);
  assert.ok(document.activeElement === page.find('[data-press="ins.20.depth"]'));
  assert.deepEqual([main(page).scrollTop, search()], [120, '?p=logbook&tab=Flights']);
  await go(1);
  assert.equal(title(page), STABLE, 'and Forward goes there again');
  page.click(page.find('[data-press="ins.answer.back"]'));
  // Pressed twice: one step.
  page.click(page.find('[data-press="ins.answer.back"]'));
  await long();
  assert.equal(page.all('#last-20').length, 1);
  await noneLeft('Approach');
});

test('risk 2: three steps down and three back, by the page and by the browser, are the same pages with their choices and their place', async () => {
  makeAll();
  for (const by of ['page', 'browser', 'keys']) {
    const page = await openStable(), up = async () => { if (by === 'page') await press(page, 'up'); else if (by === 'browser') await go(-1); else { page.key('ArrowLeft', { altKey: true }); await long(); } };
    await press(page, 'choose');
    main(page).scrollTop = 300;
    await press(page, 'flight');
    assert.deepEqual([place(page), title(page), search(), main(page).scrollTop, page.text('#from')], ['Flights', 'f-1', '?p=logbook&tab=Flights&flight=f-1', 0, '{"tab":"home","q":"stable"}']);
    assert.equal(document.activeElement!.textContent, 'f-1');
    assert.equal(page.text('[data-press="test.choose"]'), 'none', 'a choice belongs to its own page');
    await press(page, 'set');
    assert.deepEqual([title(page), search(), depth()], ['type=XTWN;word=a%3Bb', '?p=logbook&tab=Flights&set=type%3DXTWN%3Bword%3Da%253Bb', 3]);
    await up();
    assert.deepEqual([title(page), search()], ['f-1', '?p=logbook&tab=Flights&flight=f-1']);
    await up();
    assert.deepEqual([place(page), title(page), page.text('[data-press="test.choose"]'), main(page).scrollTop], ['Insights', 'stable', 'second', 300]);
    assert.ok(document.activeElement === page.find('[data-press="test.flight"]'));
    await up();
    assert.deepEqual([page.all('#last-20').length, search()], [1, '?p=logbook&tab=Flights']);
    await noneLeft(by);
  }
});

test('risk 2: Back, Forward and Back again find the height and the press each time, and they are of that place alone', async () => {
  makeAll();
  const page = await openStable();
  main(page).scrollTop = 300;
  await press(page, 'flight');
  const stands = () => [title(page), main(page).scrollTop, (document.activeElement as HTMLElement).dataset.press];
  for (let i = 0; i < 2; i++) {
    await go(-1);
    assert.deepEqual(stands(), ['stable', 300, 'test.flight']);
    main(page).scrollTop = 40;
    await go(1);
    assert.deepEqual([...stands(), document.activeElement!.textContent], ['f-1', 0, undefined, 'f-1']);
  }
  // Another place on the same step has none of it.
  await go(-1);
  await go(-1);
  assert.equal(main(page).scrollTop, 120);
  page.click(page.find('[data-press="ins.20.depth"]'));
  await long();
  assert.deepEqual([title(page), main(page).scrollTop, document.activeElement!.textContent], ['stable', 0, 'stable']);
});

test('risk 2: after a reload Back finds the height, the press and the choice of the page before too', async () => {
  makeAll();
  await openStable();
  let page = await reload();
  main(page).scrollTop = 250;
  await go(-1);
  assert.deepEqual([page.all('#last-20').length, main(page).scrollTop], [1, 120]);
  assert.ok(document.activeElement === page.find('[data-press="ins.20.depth"]'));
  page = await openStable();
  await press(page, 'choose');
  main(page).scrollTop = 70;
  await press(page, 'flight');
  page = await reload();
  main(page).scrollTop = 250;
  await go(-1);
  assert.deepEqual([title(page), main(page).scrollTop, page.text('[data-press="test.choose"]'), (document.activeElement as HTMLElement).dataset.press], ['stable', 70, 'second', 'test.flight']);
});

test('risk 2: a page that reads for itself has its height and its press once that is there, unless the pilot has gone on', async () => {
  makeAll();
  let come = () => {};
  const Inner = ({ reading }: { reading: boolean }) => { useReading(reading); return null; };
  const Late = ({ down }: TabProps) => {
    const [there, set] = useState(false);
    come = () => set(true);
    // A page may read, and a part inside of it too: the last of them counts.
    useReading(false);
    return createElement('div', {}, createElement(Inner, { reading: !there }), createElement('h2', { tabIndex: -1 }, 'late'), there && createElement('button', { type: 'button', 'data-press': 'test.flight', onClick: () => down({ tab: 'logbook', flight: 'f-1' }) }));
  };
  Object.assign(parts.find((e) => e.id === 'answer')!, { load: async () => ({ default: Late }) });
  const page = await openStable();
  for (const goneOn of [false, true]) {
    act(() => come());
    main(page).scrollTop = 300;
    await press(page, 'flight');
    await go(-1);
    assert.deepEqual([main(page).scrollTop, document.activeElement!.textContent], [0, 'late']);
    if (goneOn) main(page).scrollTop = 30;
    act(() => come());
    assert.deepEqual([main(page).scrollTop, (document.activeElement as HTMLElement).dataset.press], goneOn ? [30, undefined] : [300, 'test.flight']);
  }
});

test('risk 2: a tab, the rail and a notification take the steps off, and the next Back is that of before', async () => {
  makeAll();
  for (const way of ['You', 'Insights', 'Fly', 'Logbook', 'Settings', 'notification']) {
    const page = await openStable();
    await press(page, 'goal');
    assert.deepEqual([title(page), search(), depth()], ['goal', '?p=logbook&tab=Insights', 2]);
    if (way === 'You') await tab(page, way);
    // The tab that is marked is no press; from a flight Insights is.
    else if (way === 'Insights') { await press(page, 'flight'); await tab(page, way); }
    else if (way === 'notification') { act(() => told.forEach((f) => f({ data: { open: 'flight' } }))); await long(); }
    else { page.click(page.button(way)); await long(); }
    if (way === 'You' || way === 'Insights') assert.deepEqual([place(page), search()], [way, `?p=logbook&tab=${way}`]);
    else if (way === 'Logbook') assert.deepEqual([place(page), search()], ['Flights', '?p=logbook&tab=Flights']);
    else assert.deepEqual([rail(page), search()], [way === 'Settings' ? way : 'Fly', ''], way);
    await noneLeft(way);
  }
});

test('risk 2: into a plugin\'s settings and back is a step of its own over the others, and leaving Settings another way takes all off', async () => {
  makeAll();
  const page = await openStable();
  await press(page, 'flight');
  await press(page, 'network');
  assert.deepEqual([rail(page), window.history.state], ['Settings', 'waypoint-plugin']);
  await go(-1);
  assert.deepEqual([rail(page), title(page), search(), depth()], ['Logbook', 'f-1', '?p=logbook&tab=Flights&flight=f-1', 2]);
  await go(-1);
  assert.equal(title(page), 'stable');
  await go(-1);
  await noneLeft('back');
  for (const way of ['Fly', 'Logbook']) {
    const again = await openStable();
    await press(again, 'network');
    again.click(again.button(way));
    await long();
    assert.equal(rail(again), way);
    await noneLeft(way);
  }
});

test('"Plan it" fills in Fly and sends nothing, and Back is Insights at the same height and focus; what is no airport is not taken, nor over what is there', async () => {
  const told = () => { const s = load('start-recent'); Object.assign(s.setup, { featured: 'justFly', simbrief: 'none', airline: 'none' }); s.offer!.from = null; return s; };
  window.history.replaceState({ before: 1 }, '', '/');
  window.history.pushState(null, '', '/');
  const line = await openLogbook({ told: told(), insights: goViews.ideas(), history: historyAt() }, 'Insights', { gets: { '/api/airports/names?codes=XEXE': () => ({}) } }), { page, sent } = line;
  end = line.end;
  const plan = async (i: number) => { const by = page.all('[data-press="ins.go.plan"]')[i] as HTMLElement; main(page).scrollTop = 240; by.focus(); page.click(by); await long(); }, route = () => ['from', 'to'].map((id) => page.all(`[data-press="fly.pick.${id}"]`)[0]?.textContent!.match(/XEX\w/)?.[0]);
  // The directory doesn't know XEXE.
  await plan(2);
  assert.deepEqual([rail(page), ...route()], ['Fly', undefined, undefined]);
  assert.match(document.querySelector('.wl-toast')?.textContent ?? '', /XEXA to XEXE is not filled in/);
  for (const [i, to] of [[0, 'XEXB'], [1, 'XEXC']] as const) {
    await go(-1);
    assert.deepEqual([rail(page), place(page), main(page).scrollTop, search()], ['Logbook', 'Insights', 240, '?p=logbook&tab=Insights']);
    assert.ok(document.activeElement === page.all('[data-press="ins.go.plan"]')[i === 0 ? 2 : 0]);
    await plan(i);
    assert.deepEqual([rail(page), ...route(), search()], ['Fly', 'XEXA', to, '']);
  }
  assert.deepEqual(sent.map((s) => s.url), []);
  await go(-1);
  await noneLeft('Plan it');
});

test('from Fly for an idea on to a plugin\'s settings: both ways back stand, also after a reload, and an open booking is not left for the idea', async () => {
  const open = async (featured: string, more: object = {}) => {
    end();
    window.history.replaceState({ before: 1 }, '', '/');
    window.history.pushState(null, '', '/');
    const told = load('start-recent');
    Object.assign(told, { needs: { simbriefVatsim: ['vatsim'] } });
    Object.assign(told.setup, { featured, simbrief: 'saved', airline: 'saved', vatsim: 'saved', bookForMe: true });
    told.offer!.from = null;
    const line = await openLogbook({ told, insights: goViews.ideas(), history: historyAt() }, 'Insights', { ...core, insights: async () => goViews.ideas(), ...more });
    end = line.end;
    line.page.click(line.page.find('[data-press="ins.go.plan"]'));
    await long();
    assert.equal(rail(line.page), 'Fly');
    return line.page;
  };
  let page = await open('simbriefVatsim');
  page.click(page.find('[data-press="plg.toPlugins"]'));
  await long();
  assert.equal(rail(page), 'Settings');
  await go(-1);
  assert.deepEqual([rail(page), search()], ['Fly', '']);
  await go(-1);
  assert.deepEqual([rail(page), place(page), search()], ['Logbook', 'Insights', '?p=logbook&tab=Insights']);
  await noneLeft('settings and back');
  await open('simbriefVatsim');
  page = await reload();
  assert.equal(rail(page), 'Fly');
  await go(-1);
  assert.deepEqual([rail(page), place(page), search()], ['Logbook', 'Insights', '?p=logbook&tab=Insights']);
  await noneLeft('reload on Fly');
  const booking = airlineLists({ open: { from: 'XEXA', to: 'XEXD', listName: null, listCode: 'XEXA' } });
  page = await open('vamsysVatsim', { lists: { view: async () => booking } });
  assert.match(document.querySelector('.wl-toast')?.textContent ?? '', /XEXA to XEXB is not filled in.*It stays as you left it/);
  assert.match(page.find('[data-press="fly.pick.way"]').textContent!, /Example Air/);
});

test('risk 2: Back over a debrief closes it and stays on the page it was opened from', async () => {
  makeAll();
  const page = await openStable();
  await press(page, 'flight');
  await press(page, 'debrief');
  assert.deepEqual([page.asked, page.all('[role="tab"]').length], [['f1'], 0]);
  await go(-1);
  assert.deepEqual([title(page), depth()], ['f-1', 2]);
  await go(-1);
  assert.equal(title(page), 'stable');
});

test('a step forward to a page that was left leads nowhere and is taken off', async () => {
  makeAll();
  const page = await openStable();
  await go(-1);
  page.click(page.button('Fly'));
  await long();
  await go(1);
  assert.deepEqual([rail(page), depth(), search()], ['Fly', 0, '']);
  await noneLeft('forward');
});

test('a reload stays on its step, and one on the goal or the year opens its tab with the steps off', async () => {
  makeAll();
  await openStable();
  let page = await reload();
  assert.deepEqual([title(page), depth()], ['stable', 1]);
  await press(page, 'flight');
  page = await reload();
  assert.deepEqual([title(page), page.text('#from')], ['f-1', '{"tab":"home","q":"stable"}']);
  await press(page, 'up');
  assert.deepEqual([title(page), search()], ['stable', '?p=logbook&tab=Insights&q=stable']);
  await go(-1);
  await noneLeft('reload');
  for (const [name, under] of [['goal', 'Insights'], ['year', 'You']]) {
    await press(await openStable(), name);
    page = await reload();
    assert.deepEqual([place(page), page.all('[data-press="test.up"]').length, search()], [under, 0, `?p=logbook&tab=${under}`]);
    await noneLeft(name);
  }
});

test('risk 3: what is foreign in an address opens a page of wayPoint and is never markup', async () => {
  makeAll();
  const odd = '%3Cimg%20src%3Dx%20onerror%3D1%3E', cases: [string, string, string | null][] = [['q', 'Insights', 'stable'], ['flight', 'Flights', 'f-1'], ['set', 'Flights', 'type=XTWN']].flatMap(([name, under, good]) => [
    // The core judges a set: it is drawn as the text it is.
    [`tab=${under}&${name}=${odd}`, under, name === 'set' ? '<img src=x onerror=1>' : null], [`tab=${under}&${name}=${good}&${name}=${good}`, under, null], [`tab=${under}&${name}=${'x'.repeat(2000)}`, under, null],
    [`tab=${under}&${name}=%E0%A4%A`, under, null], [`tab=${under}&${name}=`, under, null], [`tab=You&${name}=${good}`, 'You', null],
  ] as [string, string, string | null][]);
  for (const [at, under, says] of [...cases, ['tab=Flights&flight=f-1&set=type%3DXTWN', 'Flights', null] as const]) {
    const page = await openAt(`/?p=logbook&${at}`);
    assert.equal(place(page), under, at.slice(0, 60));
    assert.equal(page.all('[data-press="test.up"]').length ? title(page) : null, says, at.slice(0, 60));
    assert.equal(page.all('#logbook-part img[src="x"]').length, 0);
  }
  // Longer than a set may be: its tab, never a shorter set.
  const page = await openAt('/?p=logbook&tab=Insights&q=plan');
  await press(page, 'long');
  assert.deepEqual([place(page), search()], ['Flights', '?p=logbook&tab=Flights']);
});

test('risk 4: how a page was left is trusted only when it is whole', async () => {
  makeAll();
  const left = { scroll: 70, press: 'test.flight', nth: 0 }, whole = { choices: [['chosen', 'second']], left };
  for (const [kept, stands] of [[whole, true], ['x', false], [{ left }, false], [{ choices: [['chosen', { a: 1 }]], left }, false], [{ choices: [], left: { ...left, scroll: -1 } }, false], [{ choices: [], left: { ...left, press: '"], *' } }, false], [{ choices: Array(21).fill(['chosen', 'second']), left }, false]] as const) {
    end();
    window.history.replaceState({ waypointPlace: { at: { tab: 'home', q: 'plan' }, depth: 0, kept } }, '', '/?p=logbook&tab=Insights&q=plan');
    window.history.pushState({ waypointPlace: { at: { tab: 'logbook', flight: 'f-1' }, depth: 1, from: { tab: 'home', q: 'plan' } } }, '', '/?p=logbook&tab=Flights&flight=f-1');
    const page = await reload();
    await go(-1);
    assert.deepEqual([title(page), main(page).scrollTop, page.text('[data-press="test.choose"]')], stands ? ['plan', 70, 'second'] : ['plan', 0, 'none'], JSON.stringify(kept).slice(0, 80));
  }
});

test('risk 4: a state of another shape or of another page is not trusted: the page opens as by its address', async () => {
  makeAll();
  const at = { tab: 'home', q: 'plan' };
  for (const state of ['waypoint', 7, [1], { kept: 1 }, { waypointPlace: 'x' }, { waypointPlace: { at, depth: -1 } }, { waypointPlace: { at, depth: 1.5 } }, { waypointPlace: { at, depth: 1e9 } }, { waypointPlace: { at: { tab: 'home', q: '<b>' }, depth: 1 } },
    { waypointPlace: { at: { tab: 'nothing' }, depth: 1 } }, { waypointPlace: { at: { tab: 'logbook', flight: 'f-1' }, depth: 1 } }, { waypointPlace: { at: { tab: 'home', q: 'plan', flight: 'f-1' }, depth: 1 } }]) {
    const page = await openAt('/?p=logbook&tab=Insights&q=plan', state), say = JSON.stringify(state);
    assert.deepEqual([title(page), page.text('#from'), depth()], ['plan', '{"tab":"home"}', 0], say);
    if (typeof state !== 'object' || !('waypointPlace' in state)) assert.deepEqual(window.history.state, state, 'left alone');
    // Its way back is the tab, not a step of the browser.
    await press(page, 'up');
    assert.deepEqual([place(page), page.all('#last-flight').length], ['Insights', 1], say);
  }
  // Another page keeps to its own address.
  const page = await openAt('/', { waypointPlace: { at, depth: 0 } });
  assert.equal(rail(page), 'Fly');
});
