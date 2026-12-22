// The backups on the page: Settings › Logbook, and the line on the other pages. A phone reads both and presses nothing.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { BackupCalls, BackupView } from './answer.ts';
import type { BackupNotice } from './state.ts';
import { act, close, createElement, createRoot, document, source } from './testing/dom.ts';

after(close);

const view = (over: Partial<BackupView> = {}): BackupView => ({ on: true, state: 'idle', last: '2026-12-19T21:52:00Z', kept: 10, upgrade: false, notice: null, ...over });
const failed = (why: BackupNotice['why'], flight = 'WPT101'): BackupNotice => ({ state: 'failed', why, flight });
const damaged: BackupNotice = { state: 'damaged', at: '2026-12-19T21:52:00Z', flights: 41 };

async function mount(what: 'card' | 'line', start: BackupView, here: 'pc' | 'device' = 'pc', refuse?: string) {
  const { BackupContext, useBackupLine } = await source('/src/useBackup.ts');
  const { BackupCard } = await source('/src/components/BackupCard.tsx');
  const { LockContext } = await source('/src/components/LockButton.tsx');
  const { ToastContext } = await source('/src/useToast.ts');
  const presses: unknown[][] = [], toasts: string[] = [];
  let now = start;
  const press = (...said: unknown[]) => {
    presses.push(said);
    if (refuse) return Promise.reject(Object.assign(new Error(refuse), { code: 'backup-put-back' }));
    if (said[0] === 'turn') now = { ...now, on: said[1] as boolean };
    if (said[0] === 'again' || said[0] === 'use') now = { ...now, notice: null };
    return Promise.resolve(now);
  };
  const calls: BackupCalls = {
    get: async () => now, turn: (on) => press('turn', on), again: () => press('again'), leave: () => press('leave'),
    use: (at) => press('use', at), folder: () => press('folder'),
  };
  const Line = () => createElement('ul', null, useBackupLine(start.notice).map((l: { title: string; body: string; action?: { label: string; run: () => void }; second?: { label: string; run: () => void } }) =>
    createElement('li', { key: l.title }, `${l.title} ${l.body}`,
      [l.action, l.second].filter((a) => a).map((a) => createElement('button', { key: a!.label, onClick: a!.run }, a!.label)))));
  document.body.innerHTML = '';
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const lock = { pinSet: false, lockNow: () => {}, pin: {}, phone: {}, here };
  await act(async () => root.render(
    createElement(LockContext.Provider, { value: lock }, createElement(ToastContext.Provider, { value: (t: { title: string }) => toasts.push(t.title) },
      createElement(BackupContext.Provider, { value: calls }, what === 'card' ? createElement(BackupCard, { notice: start.notice }) : createElement(Line))))));
  const buttons = () => [...host.querySelectorAll('button')].map((b) => b.textContent || b.getAttribute('aria-label'));
  const click = (words: string) => act(async () => { [...host.querySelectorAll('button')].find((b) => (b.textContent || b.getAttribute('aria-label')) === words)!.click(); });
  return { host, presses, toasts, buttons, click, unmount: () => act(() => root.unmount()) };
}

const title = 'Back up after every completed flight';

test('the card says when the last copy was made and how many are kept, and the switch turns it off', async () => {
  const p = await mount('card', view({ upgrade: true }));
  assert.match(p.host.textContent!, /On · Last copy .*19 Dec.*21:52Z, 10 kept\./);
  assert.match(p.host.textContent!, /Copy from before an upgradeKept/);
  assert.match(p.host.textContent!, /A backup holds the same as your logbook.*stays on this PC/);
  assert.doesNotMatch(p.host.textContent!, /every \d|✓/);
  await p.click(title);
  assert.match(p.host.textContent!, /Off · /);
  await p.click('Open the folder');
  assert.deepEqual(p.presses, [['turn', false], ['folder']]);
  p.unmount();
});

test('with no copy yet the card says when the first is made, and a wait says what for', async () => {
  const none = await mount('card', view({ last: null, kept: 0 }));
  assert.match(none.host.textContent!, /The first copy is made after your next completed flight\./);
  assert.doesNotMatch(none.host.textContent!, /before an upgrade/);
  none.unmount();
  const waits = await mount('card', view({ state: 'waiting' }));
  assert.match(waits.host.querySelector('[role="status"]')!.textContent!, /once your flight has ended/);
  waits.unmount();
});

test('a copy that failed says why and that the flights are safe, with Try again', async () => {
  for (const [why, words] of [['noRoom', /too little free space.*safe in the main file/], ['cantWrite', /could not write the copy.*safe in the main file/],
    ['notWhole', /did not pass its check.*earlier backups stay/]] as const) {
    const p = await mount('line', view({ notice: failed(why) }));
    assert.match(p.host.textContent!, /^The backup after WPT101 could not be made\./);
    assert.match(p.host.textContent!, words);
    assert.deepEqual(p.buttons(), ['Try again', 'Not now']);
    await p.click('Try again');
    await p.click('Not now');
    assert.deepEqual(p.presses, [['again'], ['leave']]);
    p.unmount();
  }
  const unnamed = await mount('card', view({ notice: failed('noRoom', '') }));
  assert.match(unnamed.host.textContent!, /The backup after your last flight could not be made\./);
  await unnamed.click('Try again');
  assert.equal(unnamed.host.querySelector('[data-part="notice"]'), null);
  unnamed.unmount();
});

test('a damaged file: the backup is offered with its time and flights, and Use it sends that time', async () => {
  const p = await mount('line', view({ notice: damaged }));
  assert.match(p.host.textContent!, /can't read your flights file\. Nothing is being saved\. The newest good backup is from .*19 Dec.*21:52Z, with 41 flights\./);
  assert.deepEqual(p.buttons(), ['Use it', 'Leave it']);
  await p.click('Use it');
  assert.deepEqual([p.presses, p.toasts], [[['use', damaged.at]], ['Your flights are back']]);
  p.unmount();
  const refused = await mount('line', view({ notice: damaged }), 'pc', 'The backup did not open. Your flights file is back as it was.');
  await refused.click('Use it');
  assert.match(refused.host.textContent!, /Your flights file is back as it was\./);
  assert.deepEqual(refused.toasts, []);
  refused.unmount();
});

test('a file that could not be put back says how to; a new one beside a damaged one says where that is', async () => {
  const stuck = await mount('line', view({ notice: { state: 'stuck', file: 'waypoint.sqlite.damaged-20261219T215200Z' } }));
  assert.match(stuck.host.textContent!, /as waypoint\.sqlite\.damaged-20261219T215200Z\. Rename it back to waypoint\.sqlite while wayPoint is closed\./);
  assert.deepEqual(stuck.buttons(), []);
  stuck.unmount();
  const beside = await mount('line', view({ notice: { state: 'beside', file: 'waypoint.sqlite.damaged-20261219T215200Z' } }));
  assert.match(beside.host.textContent!, /started a new flights file.*still in wayPoint's data folder as waypoint\.sqlite\.damaged-20261219T215200Z\./);
  await beside.click('OK');
  assert.deepEqual(beside.presses, [['leave']]);
  beside.unmount();
});

test('a missing file whose backups are held says the cause and what to do, on every page', async () => {
  const { banners } = await source('/src/viewModel.ts');
  for (const onFlight of [true, false]) {
    const [line] = banners({ recorder: { state: 'failed', problem: 'backups-unavailable' }, sim: { state: 'ok' }, flight: null }, false, onFlight);
    assert.equal(line.title, "wayPoint can't read your backups");
    assert.match(line.body, /file is missing, and nothing is being saved\. Another program may be holding the backups\. Close it, or restart wayPoint\.$/);
  }
});

test('X14: a phone reads the line and the card, and has nothing to press', async () => {
  for (const notice of [damaged, failed('noRoom')]) {
    const line = await mount('line', view({ notice }), 'device');
    assert.match(line.host.textContent!, /Answer on the PC\./);
    assert.deepEqual(line.buttons(), []);
    line.unmount();
    const card = await mount('card', view({ notice }), 'device');
    assert.deepEqual(card.buttons(), [title]);
    assert.ok(card.host.querySelector('button')!.disabled);
    card.unmount();
  }
});

test('the offer takes the place of the line that the file can\'t be used, and that line is back after Leave it', async () => {
  const { banners } = await source('/src/viewModel.ts');
  const s = (backup?: BackupNotice) => ({ recorder: { state: 'failed', problem: 'store-unreadable' }, backup });
  assert.deepEqual(banners(s(damaged), false, false), []);
  assert.equal(banners(s(), false, false)[0].title, "wayPoint can't use the flight file");
  // On the flight's own page the offer does not show, so the line stays.
  assert.equal(banners({ ...s(damaged), sim: { state: 'ok' }, flight: null }, false, true)[0].title, "wayPoint can't use the flight file");
});
