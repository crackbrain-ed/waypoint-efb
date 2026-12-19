import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, render, type Options, type Page } from './testing/dom.ts';
import { openAccount } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';
import { CoreError, type SetupPost } from './answer.ts';
import type { HistoryState, SetupView } from './state.ts';

after(close);

const settle = () => act(async () => {});
const question = () => new CoreError('Your imported VATSIM history is still here. Choose what happens to it.', 409, 'history-question');
const kept: HistoryState = {
  hasId: true, state: 'idle', read: null, total: null, problem: null, preview: null,
  kept: { sessions: 87, onlineMinutes: 12720, at: '2026-01-10T09:00:00+00:00' }, added: null,
};

/** A core that asks about the history until the post says what happens to it. */
const asking = (view: SetupView) => async (post: SetupPost) => {
  if ((post[0] === 'vatsim' || post[0] === 'vatsim/skip') && !post[1]?.history) throw question();
  return post[0] === 'vatsim' ? { ...view, vatsimId: post[1].value, vatsim: 'saved' as const } : view;
};

const vatsimPosts = (page: Page) => page.setupPosts.filter((p) => p[0].startsWith('vatsim'));
const dialog = (page: Page) => page.all('.wp-dialog[role="dialog"][aria-modal="true"]')[0];
const press = async (page: Page, name: string) => {
  page.click(page.button(name));
  await settle();
};
const type = (page: Page, selector: string, value: string) => {
  const input = page.find<HTMLInputElement>(selector);
  const set = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(input), 'value')!.set!;
  act(() => {
    set.call(input, value);
    input.dispatchEvent(new (input.ownerDocument.defaultView!).Event('input', { bubbles: true }));
  });
};

async function connections(options: Options = {}) {
  const view = loadSetup('vamsys-connections');
  const page = render(load('start-empty'), { setup: view, postSetup: asking(view), ...options });
  await openAccount(page, 'VATSIM');
  await press(page, 'Change VATSIM');
  type(page, '#vatsim-in', '7654321');
  page.click(page.find('#vatsim-edit button'));
  await settle();
  return page;
}

test('the VATSIM account in Flows asks what happens to the history, and posts the answer with the ID', async () => {
  for (const [button, history] of [['Keep it', 'keep'], ['Remove the imported history', 'remove']]) {
    const page = await connections();
    assert.match(dialog(page).textContent!, /You have imported VATSIM history/);
    assert.ok(page.find('.wp-app__main').hasAttribute('inert'), 'the rest is inert');
    await press(page, button);
    assert.equal(dialog(page), undefined);
    assert.deepEqual(vatsimPosts(page), [['vatsim', { value: '7654321' }], ['vatsim', { value: '7654321', history }]]);
    assert.ok(page.find('#vatsim-edit').hasAttribute('hidden'), 'the field closes');
    page.unmount();
  }
});

test('turned down, the typed ID stays and no problem is shown', async () => {
  const page = await connections();
  await press(page, "Don't change the ID");
  assert.equal(dialog(page), undefined);
  assert.equal(vatsimPosts(page).length, 1);
  assert.equal(page.find<HTMLInputElement>('#vatsim-in').value, '7654321');
  assert.doesNotMatch(page.app.textContent!, /still here/);
  page.unmount();
});

/** The first run, walked from Welcome by `presses` of its main button. */
async function firstRun(view: SetupView, presses: number, options: Options = {}) {
  const snapshot = load('start-empty');
  snapshot.setup!.stored = false;
  const page = render(snapshot, { setup: view, postSetup: asking(view), history: async () => kept, ...options });
  await settle();
  for (let i = 0; i < presses; i++) await press(page, i === 0 ? 'Set up' : 'Continue');
  return page;
}

test('on the first run a turned down question keeps the page, and Finish later does not go on', async () => {
  const view = loadSetup('vamsys-done');
  const page = await firstRun(view, 3);
  type(page, '#id-vatsim-in', '7654321');
  page.click(page.all('a').find((a) => a.textContent === 'Finish later')!);
  await settle();
  assert.ok(dialog(page));
  await press(page, "Don't change the ID");
  assert.ok(!page.setupPosts.some((p) => p[0] === 'done' || p[0] === 'airline'));
  assert.equal(page.find<HTMLInputElement>('#id-vatsim-in').value, '7654321');

  await press(page, 'Continue');
  await press(page, 'Keep it');
  assert.deepEqual(vatsimPosts(page).at(-1), ['vatsim', { value: '7654321', history: 'keep' }]);
  page.unmount();
});

test('skipping the ID on the first run asks too', async () => {
  const page = await firstRun(loadSetup('vamsys-done'), 3);
  page.click(page.all('a').find((a) => a.getAttribute('aria-label') === 'Skip VATSIM')!);
  await settle();
  await press(page, 'Remove the imported history');
  assert.deepEqual(vatsimPosts(page), [['vatsim/skip'], ['vatsim/skip', { history: 'remove' }]]);
  page.unmount();
});

test('the last step offers the history when the ID is saved, and says what is already in without controls', async () => {
  const offered = await firstRun(loadSetup('vamsys-done'), 5, { history: async () => ({ ...kept, kept: null }) });
  offered.button('Start a flight');
  assert.match(offered.text('.wp-seed'), /Start with the flying you have already done.*See what VATSIM has/);
  offered.unmount();
  const stored = await firstRun(loadSetup('vamsys-done'), 5);
  assert.equal(stored.text('.wp-seed'), 'Your VATSIM history is in87 sessions, 212 h online');
  stored.unmount();
  const none = await firstRun({ ...loadSetup('vamsys-done'), vatsim: 'skipped', vatsimId: null }, 5);
  assert.equal(none.all('.wp-seed').length, 0);
  none.unmount();
});
