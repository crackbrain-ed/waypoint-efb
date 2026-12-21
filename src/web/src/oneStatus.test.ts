// One status, said once (1.0.11, N2): a check mark is the word "done". Beside a check there is no "Done"; where the word
// goes, a screen reader still hears it (X28). Everywhere else a status word stands without a check (N2b, X28b).
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { askQueue } from './asks.ts';
import { chainProgress, type ChainStep } from './flyModel.ts';
import type { SetupView, Snapshot } from './state.ts';
import { act, close, createElement, createRoot, document, render, source, type Page } from './testing/dom.ts';
import { doneTwice } from './testing/oneStatus.ts';
import { openFlows } from './testing/flows.ts';
import { load, loadDebrief, loadSetup, type Name } from './testing/snapshots.ts';
import { ticketView } from './ticket.ts';

after(close);

/** What the eye reads: the text without the words kept for a screen reader. */
const seen = (el: Element) => {
  const copy = el.cloneNode(true) as Element;
  for (const hidden of copy.querySelectorAll('.wp-visually-hidden')) hidden.remove();
  return (copy.textContent ?? '').trim();
};
/** What a screen reader gets: the text, hidden words included, and the labels. */
const heard = (el: Element) => [el.textContent, ...[el, ...el.querySelectorAll('[aria-label]')].map((e) => e.getAttribute('aria-label'))].filter(Boolean).join(' ');
const marks = (el: Element) => [...el.querySelectorAll('use')].map((u) => u.getAttribute('href'));
const closedItem = (page: Page, state: string) => {
  const items = page.all('.wp-ask-queue__item[data-state="closed"]');
  const titles = askQueue(load('vamsys-pegasus-start'), null).items.filter((i) => i.ask?.state === state).map((i) => i.title);
  return items.find((i) => titles.includes(i.querySelector('.wp-ask-queue__title')!.textContent!))!;
};

test('N2.1, X28: a done service on the open leg has the full bar and the check, no "Done"; the picture still says it', () => {
  const page = render(load('plan-ready'));
  const done = page.all('.ol-sv[data-state="done"]');
  assert.ok(done.length > 0);
  for (const row of done) {
    assert.ok(row.querySelector('rect.ol-g-done'), 'the full bar');
    assert.deepEqual(marks(row).filter((m) => m === '#i-check'), ['#i-check']);
    assert.doesNotMatch(row.textContent!, /Done/);
  }
  const label = page.find('.ol-instr__svg').getAttribute('aria-label')!;
  for (const row of done) assert.match(label, new RegExp(`${row.querySelector('text')!.textContent}: done\\.`, 'i'));
  page.unmount();
});

test('N2.1: a closed ask in the list says its time, not "Done" again', () => {
  const s = load('vamsys-pegasus-start');
  const when = Object.fromEntries(askQueue(s, null).items.filter((i) => i.state === 'closed').map((i) => [i.ask!.state, i.when]));
  assert.deepEqual(when, { seen: 'Seen by wayPoint 10:00Z', done: '10:00Z' });
  const skipped = askQueue(load('starting-held-skipped'), null).items.filter((i) => i.ask?.state === 'skipped');
  assert.deepEqual(skipped.map((i) => i.when), ['10:00Z']);
});

test('N2.1, N2.2, X28: done and seen in the list are the check alone, and a screen reader hears "Done"', () => {
  const page = render(load('vamsys-pegasus-start'));
  for (const state of ['done', 'seen']) {
    const item = closedItem(page, state);
    const cell = item.querySelector('.wp-ask-queue__close')!;
    assert.deepEqual(marks(cell), ['#i-ok'], state);
    assert.equal(seen(cell), '', state);
    assert.match(heard(cell), /\bDone\b/, state);
    assert.equal(seen(item.querySelector('.wp-ask-queue__when')!), state === 'done' ? '10:00Z' : 'Seen by wayPoint 10:00Z');
  }
  page.unmount();
});

test('N2.1, X28: a skipped ask in the list is its time, and the skipped mark with "Skipped"', () => {
  const page = render(load('starting-held-skipped'));
  const item = page.all('.wp-ask-queue__item[data-state="closed"]').find((i) => i.querySelector('use[href="#i-skipped"]'))!;
  assert.equal(seen(item.querySelector('.wp-ask-queue__when')!), '10:00Z');
  assert.equal(seen(item.querySelector('.wp-ask-queue__close')!), 'Skipped');
  page.unmount();
});

test('N2.1, N2.2, X28: in the flight record a done ask is the check and its time, and a screen reader hears "Done"', () => {
  const page = render(load('vamsys-pegasus-start'));
  const done = page.find('.wp-stage--ask[data-ask="done"]');
  assert.deepEqual(marks(done), ['#i-ok']);
  assert.equal(seen(done.querySelector('.wp-stage__fact')!), '10:00Z');
  assert.doesNotMatch(seen(done), /Done/);
  assert.match(heard(done.querySelector('.wp-stage__marker')!), /\bDone\b/);
  // "Seen by wayPoint" says more than the check: it stays.
  for (const row of page.all('.wp-stage--ask[data-ask="seen"]')) assert.match(seen(row.querySelector('.wp-stage__fact')!), /^Seen by wayPoint: .* · 10:00Z$/);
  page.unmount();
});

test('N2.1: Dispatch\'s Plan step done without a plan read has no word; "Plan read" stays', () => {
  const s = load('vamsys-pegasus-start');
  const plan = () => chainProgress(s, '').find((c) => c.id === 'plan');
  assert.deepEqual([plan()?.state, plan()?.tool], ['done', 'Plan read']);
  s.flight!.plan = null;
  assert.deepEqual([plan()?.state, plan()?.tool], ['done', '']);
});

test('N2.2, X28: in the chain a check with no word beside it carries "Done" for a screen reader; one with a fact does not repeat it', async () => {
  const { Chain } = await source('/src/components/StartScreen.tsx');
  const host = document.createElement('div');
  document.body.append(host);
  const root = createRoot(host);
  const steps: ChainStep[] = [
    { id: 'book', name: 'Book', tool: 'Booked', state: 'done' },
    { id: 'plan', name: 'Plan', tool: '', state: 'done' },
    { id: 'file', name: 'File', tool: 'VATSIM', state: 'waiting' },
  ];
  act(() => root.render(createElement(Chain, { steps })));
  const [book, plan] = [...host.querySelectorAll('.fx-chain > li')];
  assert.deepEqual([seen(book), heard(book.querySelector('.fx-chain__mark')!)], ['BookBooked', '']);
  assert.equal(seen(plan), 'Plan');
  assert.match(heard(plan.querySelector('.fx-chain__mark')!), /\bDone\b/);
  assert.deepEqual(doneTwice(host), []);
  act(() => root.unmount());
  host.remove();
});

test('N2.4: the check for a check beside "Done" finds one, and passes a press named Done', () => {
  const host = document.createElement('div');
  host.innerHTML = '<ul><li><span><svg class="wp-icon"><use href="#i-ok"></use></svg>Done</span></li>'
    + '<li><button><svg class="wp-icon"><use href="#i-check"></use></svg>Done</button></li>'
    + '<li><span><svg class="wp-icon"><use href="#i-ok"></use></svg><span class="wp-visually-hidden">Done</span></span> 21:52Z</li></ul>'
    + '<svg><g class="ol-sv"><use href="#i-check"></use><text>Done</text></g></svg>';
  assert.equal(doneTwice(host).length, 2);
});

test('N2.4: no recorded flight draws a check beside "Done", anywhere on the page', () => {
  const names = readdirSync(new URL('../../../tests/fixtures/snapshots', import.meta.url)).filter((f) => f.endsWith('.json')).map((f) => f.replace(/\.json$/, '') as Name);
  assert.ok(names.length > 50);
  for (const name of names) {
    const page = render(load(name));
    assert.deepEqual(doneTwice(page.app), [], name);
    page.unmount();
  }
});

// N2b: a word or a mark, never both. Beside a status word there is no check, ok icon or tick, and the word is read and heard.
const checks = (el: Element) => [...marks(el).filter((m) => m === '#i-check' || m === '#i-ok'), ...[...el.querySelectorAll('.wp-tick')].map(() => 'tick')];
/** The word alone: seen, heard, and no check beside it. `el` is the state's own box, `row` the row it says it of. */
const alone = (el: Element, word: string | RegExp, row: Element = el) => {
  const says = typeof word === 'string' ? new RegExp(`^${word}$`) : word;
  assert.match(seen(el), says);
  assert.equal(el.closest('[aria-hidden="true"], [hidden]'), null, 'a screen reader gets the word');
  assert.match(heard(el), says);
  assert.deepEqual(checks(row), []);
};
const settle = () => act(async () => {});
const connected = () => ({ ...loadSetup('connections'), vatsim: 'saved' as const, vatsimId: '9000001' });
async function accountRow(name: string, tool: string, setup = connected(), change: (s: Snapshot) => void = () => {}) {
  const snapshot = load('start-empty');
  change(snapshot);
  const page = render(snapshot, { setup });
  await openFlows(page, name === 'Flightradar24 account' ? 'Free flight' : 'vAMSYS');
  page.click(page.button(name));
  await settle();
  const row = page.all('.wp-conn').find((r) => r.textContent!.includes(tool))!;
  return { page, row, state: row.querySelector('.wp-conn__state')! };
}

test('N2b.1, X28b: a saved name on the account sheet says "Saved" alone; one that is missing keeps its mark', async () => {
  const saved = await accountRow('SimBrief account', 'SimBrief');
  alone(saved.state, 'Saved');
  saved.page.unmount();
  const missing = await accountRow('SimBrief account', 'SimBrief', { ...connected(), simbrief: 'none', identifier: null });
  assert.equal(seen(missing.state), 'Not added yet');
  assert.deepEqual(marks(missing.state), ['#i-hand']);
  missing.page.unmount();
});

test('N2b.1, X28b: the VATSIM row says "Signed in" alone; signed out keeps its mark, and only a read has the reading sign', async () => {
  const at = (session: 'signedIn' | 'signedOut' | 'checking') => accountRow('VATSIM account', 'VATSIM', { ...connected(), fileForMe: true }, (s) => { s.sessions = { vatsim: session }; });
  const on = await at('signedIn');
  alone(on.state, 'Signed in');
  assert.equal(on.row.querySelectorAll('.wp-conn__state .wp-reading__ring').length, 0);
  on.page.unmount();
  const out = await at('signedOut');
  assert.deepEqual([seen(out.state), marks(out.state)], ['Not signed in', ['#i-hand']]);
  out.page.unmount();
  const reading = await at('checking');
  assert.equal(reading.row.querySelectorAll('.wp-conn__state .wp-reading__ring').length, 1);
  reading.page.unmount();
});

test('N2b.1, X28b: the vPilot row says "Found" alone; not found keeps its mark', async () => {
  const setup = connected();
  const there = await accountRow('vPilot connect', 'vPilot', { ...setup, detected: [...setup.detected.filter((d) => d.id !== 'vpilot'), { id: 'vpilot', found: true, via: null }] });
  alone(there.state, 'Found');
  there.page.unmount();
  const gone = await accountRow('vPilot connect', 'vPilot', { ...setup, detected: setup.detected.filter((d) => d.id !== 'vpilot') });
  assert.deepEqual([seen(gone.state), marks(gone.state)], ['Not found', ['#i-info']]);
  gone.page.unmount();
});

test('N2b.1, X28b: a saved Flightradar24 key is "Key saved" on its sheet and its last four in the flow, both alone', async () => {
  const setup: SetupView = { ...connected(), realWorld: { hasKey: true, last4: 'WXYZ', ceiling: 2000, monthUsed: 60, left: 1940, fr24Last30Days: 60, usageReadAt: null, source: 'adsblol' } };
  setup.flows!.justFly.find((l) => l.id === 'fr24')!.state = 'account';
  const { page, state } = await accountRow('Flightradar24 account', 'Flightradar24', setup);
  alone(state, 'Key saved');
  alone(page.all('.wp-flow-step__state').at(-1)!, 'Key …WXYZ');
  page.unmount();
});

test('N2b.1, X28b: in a flow an account is "ID saved" or "Signed in" alone; a missing one keeps its mark', async () => {
  const snapshot = load('start-empty');
  const setup = { ...connected(), fileForMe: true };
  for (const lines of Object.values(setup.flows!)) for (const l of lines) if (l.id === 'vamsys' || l.id === 'vatsim') l.state = 'account';
  const page = render(snapshot, { setup });
  await openFlows(page);
  const states = () => page.all('.wp-flow-step__state').filter((e) => !e.matches('.wp-visually-hidden'));
  const saved = states().filter((e) => seen(e) === 'ID saved');
  assert.ok(saved.length > 0);
  for (const e of saved) alone(e, 'ID saved');
  page.update({ ...snapshot, sessions: { vamsys: 'signedIn', vatsim: 'signedOut' } });
  const signedIn = states().filter((e) => seen(e) === 'Signed in');
  assert.ok(signedIn.length > 0);
  for (const e of signedIn) alone(e, 'Signed in');
  const out = states().filter((x) => seen(x) === 'Not signed in');
  assert.equal(out.length, 1);
  assert.deepEqual(checks(out[0]), [], 'a check beside "Not signed in" was wrong too');
  page.unmount();
  const none = connected();
  for (const lines of Object.values(none.flows!)) for (const l of lines) if (l.id === 'simbrief') l.state = 'notSetUp';
  const without = render(load('start-empty'), { setup: none });
  await openFlows(without);
  assert.ok(without.all('.wp-flow-step__state').some((e) => seen(e) === 'Not added' && marks(e)[0] === '#i-needs-you'));
  without.unmount();
});

test('N2b.1, X28b: first run says the sim is "Found" and "Nothing to grant", both without a check', async () => {
  const first = load('start-empty');
  first.setup!.stored = false;
  const page = render(first, { setup: loadSetup('found') });
  await settle();
  alone(page.find('.wp-wizard .wp-state'), 'Found');
  for (const name of ['Set up', 'Continue']) {
    page.click(page.button(name));
    await settle();
  }
  alone(page.find('#found-title'), /^Nothing to grant \(\d+\)$/);
  page.unmount();
});

test('N2b.1, X28b: "Dispatched" on the boarding pass has no check, and the rows under it are words alone', () => {
  const page = render(load('plan-ready'));
  const press = page.find('.ol-pass__done');
  alone(press, 'Dispatched');
  page.click(press);
  const rows = page.all('#dispatched dd');
  assert.ok(rows.length > 0);
  for (const row of rows) alone(row, /\S/);
  page.unmount();
});

test('N2b.1, X28b: the Apps sheet says "Running" and "Tracking" alone, tile and row; one that waits or failed keeps its mark', () => {
  let page = render(load('taxi-out'));
  const row = (name: RegExp) => page.all('.wp-tool-rack .wp-status-row').find((r) => name.test(r.querySelector('.wp-status-row__name')!.textContent!))!;
  const state = (name: RegExp) => row(name).querySelector('.wp-status-row__state')!;
  alone(state(/^Example sim$/), 'Running', row(/^Example sim$/));
  alone(state(/^Flight tracking$/), /^Tracking/, row(/^Flight tracking$/));
  page.unmount();
  page = render(load('starting-one-failed'));
  const all = page.all('.wp-tool-rack .wp-status-row');
  const running = all.filter((r) => r.getAttribute('data-status') === 'ok');
  assert.ok(running.length > 0);
  for (const r of running) alone(r.querySelector('.wp-status-row__state')!, /\S/, r);
  const plan = all.find((r) => r.querySelector('.wp-status-row__name')!.textContent === 'SimBrief')!;
  alone(plan.querySelector('.wp-status-row__state')!, 'Plan read', plan);
  const failed = all.find((r) => r.getAttribute('data-status') === 'failed')!;
  assert.deepEqual(marks(failed.querySelector('.wp-status-row__state')!), ['#i-failed']);
  page.unmount();
});

test('N2b.1, X28b: after the flight its tracking is "Saved" alone', () => {
  const s = load('on-stand');
  s.flight!.status = 'completed';
  s.recorder = { ...s.recorder, state: 'idle' as Snapshot['recorder']['state'] };
  const page = render(s);
  const row = page.all('.wp-tool-rack .wp-status-row').at(-1)!;
  alone(row.querySelector('.wp-status-row__state')!, 'Saved', row);
  page.unmount();
});

test('N2b.1, X28b: the foot of the rail says "Running" alone; paused keeps its mark', () => {
  const s = load('taxi-out');
  const page = render(s);
  alone(page.find('.wp-nav-rail__state'), 'Running', page.find('.wp-nav-rail__foot'));
  page.update({ ...s, sim: { ...s.sim, state: 'paused' } });
  assert.equal(page.text('.wp-nav-rail__state'), 'Paused');
  assert.deepEqual(marks(page.find('.wp-nav-rail__foot')), ['#i-paused']);
  page.unmount();
});

test('N2b.1, X28b: an app in the Start step is "Running" alone; the others keep their mark', () => {
  const page = render(load('starting-waits-sim'));
  const rows = page.all('.ol-tools li').filter((r) => r.querySelector('b'));
  const up = rows.filter((r) => r.getAttribute('data-status') === 'ok');
  assert.ok(up.length > 0 && up.length < rows.length);
  for (const r of up) alone(r.querySelector('span')!, 'Running', r);
  for (const r of rows.filter((x) => !up.includes(x))) assert.equal(marks(r).length, 1, seen(r));
  page.unmount();
  // GSX and Any2GSX share the last row.
  const s = load('starting-one-failed');
  s.flight!.asks = [];
  s.tools = s.tools.map((t) => (t.id === 'gsx' || t.id === 'any2gsx' ? { ...t, state: 'running' } : t));
  const both = render(s);
  const beside = both.all('.ol-tools li').find((r) => r.querySelector('b')?.textContent === 'GSX, Any2GSX')!;
  alone(beside.querySelector('span')!, 'Running', beside);
  both.unmount();
});

test('N2b.1, X28b: a tile of the start order says "Running" alone', async () => {
  const { StartingRun } = await source('/src/components/StartingRun.tsx');
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render(createElement(StartingRun, { snapshot: load('starting-one-failed'), disabled: false, press: () => {} })));
  const tiles = [...host.querySelectorAll('.wp-run__step')];
  const up = tiles.filter((t) => t.getAttribute('data-status') === 'ok');
  assert.ok(up.length > 0);
  for (const t of up) alone(t.querySelector('.wp-run__state')!, /^(Already r|R)unning$/, t);
  const s = load('starting-one-failed');
  s.tools = s.tools.map((t) => (t.id === 'gsx' || t.id === 'any2gsx' ? { ...t, state: 'running' } : t));
  act(() => root.render(createElement(StartingRun, { snapshot: s, disabled: false, press: () => {} })));
  const beside = host.querySelector('.wp-run__step[data-status="with-sim"]')!;
  alone(beside.querySelector('.wp-run__state')!, 'Running', beside);
  assert.deepEqual(marks(tiles.find((t) => t.getAttribute('data-status') === 'failed')!.querySelector('.wp-run__state')!), ['#i-failed']);
  act(() => root.unmount());
  host.remove();
});

test('N2b.1, X28b: a plan filed as it is says "The same" without a check on its tile; one that differs keeps its mark', () => {
  const tile = (same: boolean) => {
    const s = load('vamsys-submit');
    s.flight!.network!.filing = { ...s.flight!.network!.filing, same, differences: same ? [] : [{ filed: 'XEXA', planned: 'XEXB' }] as never };
    const found = ticketView(s, askQueue(s, null), null).open.values.find((v) => v.key === 'check');
    return found && [found.value!.map((p) => p.text).join(''), found.icon];
  };
  assert.deepEqual(tile(true), ['The same', 'clipboard']);
  assert.deepEqual(tile(false), ['Differs', 'mismatch']);
});

test('N2b.1, X28b: the question after a crash says "Running" and since when it tracks again, without a check', () => {
  const s = load('interrupted-sim-closed');
  s.sim = { ...load('cruise').sim };
  s.flight!.interruption!.recordingSince = '2026-01-10T10:30:00+00:00';
  const page = render(s);
  const rows = page.all('.wp-dialog .wp-status-row');
  const row = (name: RegExp) => rows.find((r) => name.test(r.querySelector('.wp-status-row__name')!.textContent!))!;
  alone(row(/^Example sim$/).querySelector('.wp-status-row__state')!, 'Running', row(/^Example sim$/));
  alone(row(/^Tracking again$/).querySelector('.wp-status-row__state')!, 'Since 10:30Z', row(/^Tracking again$/));
  page.unmount();
});

test('N2b.1, X28b: the resume board says the sim is running beside the sim\'s own icon, not a check', () => {
  const s = load('resume-waiting');
  s.sim = { ...load('cruise').sim };
  const page = render(s);
  const step = page.find('.wp-flow-step[data-state="verified"]');
  alone(step.querySelector('.wp-flow-step__name')!, 'Example sim is running', step);
  assert.deepEqual(marks(step), ['#i-sim']);
  page.unmount();
});

test('N2b.1, X28b: the debrief\'s bar says "The flight is saved." without a check', async () => {
  const debrief = loadDebrief('example');
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  const page = render(stand, { debrief: async () => debrief });
  page.click(page.button('Open the debrief'));
  await settle();
  alone(page.find('.wp-action-bar__text'), /^The flight is saved\./, page.find('.wp-action-bar__next'));
  page.unmount();
});

test('N2b.1, X28b: the toast says "Copied" without a check; one with news keeps its icon', async () => {
  const { Toast } = await source('/src/components/Toast.tsx');
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render(createElement(Toast, { toast: { title: 'Copied', body: 'N00°00.0′' }, onDismiss: () => {} })));
  alone(host.querySelector('.wp-toast__title')!, 'Copied', host);
  assert.equal(host.querySelectorAll('.wp-toast__icon').length, 0);
  act(() => root.render(createElement(Toast, { toast: { title: 'MSFS is running', body: '', icon: 'eye' }, onDismiss: () => {} })));
  assert.deepEqual(marks(host.querySelector('.wp-toast__icon')!), ['#i-eye']);
  act(() => root.unmount());
  host.remove();
  // The two places that show it hand over no icon.
  for (const name of ['FlightScreen', 'ReportSheet']) assert.doesNotMatch(readFileSync(new URL(`./components/${name}.tsx`, import.meta.url), 'utf8'), /'Copied'[^}]*icon/);
});

test('N2b.2: the check catches a word with its mark, wherever the mark stands, and passes a word alone', () => {
  const found = (html: string) => {
    const host = document.createElement('div');
    host.innerHTML = html;
    return doneTwice(host).length;
  };
  const icon = (name: string) => `<svg class="wp-icon"><use href="#i-${name}"></use></svg>`;
  const tick = '<svg class="wp-tick"><path d="M5 12"></path></svg>';
  for (const word of ['Done', 'Saved', 'ID saved', 'Key saved', 'Found', 'Signed in', 'Ready', 'Running', 'Already running', 'Started', 'Connected', 'Tracking', 'Dispatched', 'Copied', 'To come', 'The flight is saved.']) {
    for (const mark of [icon('ok'), icon('check'), tick]) {
      assert.equal(found(`<ul><li><span>${mark}${word}</span></li></ul>`), 1, `${word} in a row`);
      assert.equal(found(`<p><span>${mark}</span><span>${word}</span></p>`), 1, `${word} beside the mark's own box`);
    }
    assert.equal(found(`<ul><li><span>${word}</span></li></ul>`), 0, `${word} alone`);
    // A mark that says something else stays.
    for (const other of ['failed', 'needs-you', 'mismatch', 'hourglass']) assert.equal(found(`<ul><li>${icon(other)}${word}</li></ul>`), 0, `${word} with ${other}`);
  }
  assert.equal(found(`<button aria-expanded="false">${icon('check')}Dispatched</button>`), 1, 'a press that opens something says a state');
  assert.equal(found(`<label><span>Running</span><button role="checkbox">${icon('check')}</button></label>`), 0, 'a tick box is a choice');
  assert.equal(found(`<ol><li><span class="fx-chain__mark">${icon('check')}</span><span>Booked</span></li></ol>`), 0, 'a step keeps its mark and what says more (N2)');
  assert.equal(found(`<ol><li><span class="fx-chain__mark">${icon('check')}</span><span>Done</span></li></ol>`), 1, 'but not "Done"');
});

test('N2b.2: no page or sheet of a set-up wayPoint has a word with its mark', async () => {
  const page = render(load('start-recent'), { setup: connected() });
  const clean = (what: string) => assert.deepEqual(doneTwice(document), [], what);
  await openFlows(page);
  clean('Flows');
  for (const name of ['SimBrief account', 'VATSIM account', 'vAMSYS account', 'vPilot connect']) {
    page.click(page.button(name));
    await settle();
    clean(name);
    page.key('Escape');
    await settle();
  }
  for (const place of ['Logbook', 'Settings']) {
    page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === place)!);
    await settle();
    clean(place);
  }
  page.unmount();
});

test('N2b.3: the frames that show these places follow the rule', () => {
  for (const name of ['screens/01-onboarding', 'screens/04-prepare', 'screens/05-in-flight', 'screens/06-crash-resume', 'screens/11-debrief', 'screens/13-fly', 'screens/14-flows', 'screens/17-flight', 'screens/_template', 'gallery']) {
    const host = document.createElement('div');
    host.innerHTML = readFileSync(new URL(`../../../design-system/${name}.html`, import.meta.url), 'utf8');
    assert.deepEqual(doneTwice(host), [], name);
  }
});
