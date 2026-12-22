// The card "In the sim's tablet": its words in each state, its presses, and that a phone has none of it.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { TabletCalls, TabletView } from './answer.ts';
import { act, close, createElement, createRoot, document, source } from './testing/dom.ts';

after(close);

const view = (state: TabletView['state'], over: Partial<TabletView> = {}): TabletView => ({ state, wanted: false, unsure: false, ...over });

async function mount(start: TabletView, { here = 'pc', refuse }: { here?: 'pc' | 'device'; refuse?: string } = {}) {
  const { TabletCard, TabletContext } = await source('/src/components/TabletCard.tsx');
  const { LockContext } = await source('/src/components/LockButton.tsx');
  const presses: string[] = [];
  let reads = 0;
  const press = (what: string, then: TabletView) => () => {
    presses.push(what);
    return refuse ? Promise.reject(Object.assign(new Error(refuse), { code: 'settings-unavailable' })) : Promise.resolve(then);
  };
  const calls: TabletCalls = {
    get: async () => { reads++; return start; }, add: press('add', view('added', { wanted: true })), remove: press('remove', view('off')), folder: press('folder', view('off')),
  };
  document.body.innerHTML = '';
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  await act(async () => root.render(createElement(LockContext.Provider, { value: { pinSet: false, lockNow: () => {}, pin: {}, phone: {}, here } },
    createElement(TabletContext.Provider, { value: calls }, createElement(TabletCard)))));
  const buttons = () => [...host.querySelectorAll('button')].map((b) => b.textContent);
  const click = (label: string) => act(async () => { [...host.querySelectorAll('button')].find((b) => b.textContent === label)!.click(); });
  const text = (selector: string) => host.querySelector(selector)?.textContent ?? '';
  return { host, presses, buttons, click, text, words: () => text('[role="status"]'), reads: () => reads, unmount: () => act(() => root.unmount()) };
}

const UNINSTALL = 'Remove it here before you uninstall wayPoint.';

test('each state has its words and its ways on', async () => {
  const cases: [TabletView, string, string[]][] = [
    [view('off'), 'Show wayPoint in the tablet inside MSFS 2024. wayPoint adds one small app to your Community folder. An icon in the sim\'s toolbar comes with it.', ['Add to the tablet']],
    [view('adds', { wanted: true }), 'MSFS is running. wayPoint adds the app when MSFS is closed.', ['Cancel']],
    [view('adds', { wanted: true, unsure: true }), "wayPoint can't tell whether MSFS is running. It adds the app when MSFS is closed.", ['Cancel']],
    [view('updates', { wanted: true }), 'MSFS is running. wayPoint updates the app when MSFS is closed.', ['Remove']],
    [view('removes'), 'MSFS is running. wayPoint removes the app when MSFS is closed.', []],
    [view('added', { wanted: true }), 'Added. MSFS shows it after its next start.', ['Remove']],
    [view('added'), 'Added. MSFS shows it after its next start.', ['Remove']],
    [view('notFound'), "wayPoint can't find your Community folder.", ['Choose the folder']],
    [view('notFound', { removing: true }), "wayPoint can't find your Community folder. It removes the app once the folder is there.", ['Choose the folder']],
    [view('foreign', { folder: 'waypoint-efb-tablet' }), "A folder named waypoint-efb-tablet is there and is not wayPoint's. wayPoint leaves it alone.", []],
    [view('foreign', { folder: 'waypoint-efb-tablet', wanted: true }), "A folder named waypoint-efb-tablet is there and is not wayPoint's. wayPoint leaves it alone.", ['Remove']],
    [view('failed', { wanted: true, reason: 'Access is denied.' }), 'Windows did not let wayPoint write there: Access is denied.', ['Try again', 'Remove']],
    [view('failed', { reason: 'Access is denied.' }), 'Windows did not let wayPoint write there: Access is denied.', ['Try again']],
    [view('someLeft', { folder: 'waypoint-toolbar' }), "Removed. Some files in that folder are not wayPoint's. They were left.", ['Add to the tablet']],
    [view('leftOut'), "This copy of wayPoint doesn't hold the app for the tablet.", []],
  ];
  for (const [state, words, buttons] of cases) {
    const p = await mount(state);
    assert.equal(p.words(), words);
    assert.deepEqual(p.buttons(), buttons, JSON.stringify(state));
    assert.equal(p.text('.wp-inline-note'), buttons.includes('Remove') ? UNINSTALL : '');
    assert.deepEqual(p.presses, [], 'nothing without a press');
    p.unmount();
  }
});

test('a press shows what came of it; Try again does what was pressed before', async () => {
  const p = await mount(view('off'));
  await p.click('Add to the tablet');
  assert.match(p.words(), /^Added\./);
  await p.click('Remove');
  assert.match(p.words(), /^Show wayPoint/);
  assert.deepEqual(p.presses, ['add', 'remove']);
  p.unmount();
  for (const [from, label, sent] of [[view('failed', { wanted: true }), 'Try again', 'add'], [view('failed'), 'Try again', 'remove'],
    [view('adds', { wanted: true }), 'Cancel', 'remove'], [view('notFound'), 'Choose the folder', 'folder']] as const) {
    const q = await mount(from);
    await q.click(label);
    assert.deepEqual(q.presses, [sent]);
    q.unmount();
  }
});

test('a refusal is said and changes nothing', async () => {
  const p = await mount(view('off'), { refuse: "wayPoint can't save your setup. Nothing was changed." });
  await p.click('Add to the tablet');
  assert.equal(p.text('[role="alert"]'), "wayPoint can't save your setup. Nothing was changed.");
  assert.match(p.words(), /^Show wayPoint/);
  p.unmount();
});

test('a phone has no such card and asks for none', async () => {
  const p = await mount(view('off'), { here: 'device' });
  assert.equal(p.host.innerHTML, '');
  assert.equal(p.reads(), 0);
  p.unmount();
});
