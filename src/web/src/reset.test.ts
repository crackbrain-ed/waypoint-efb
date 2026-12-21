// Settings › Reset wayPoint: the sheet lists what goes, what stays and what is never touched; Erase everything
// needs the word typed; a flight turns both off with the reason.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { ResetCalls, ResetView } from './answer.ts';
import { act, close, createElement, createRoot, document, source, window } from './testing/dom.ts';

after(close);

const outline = (kind: 'settings' | 'everything') => ({
  kind, goes: ['Your settings, the tool and app list, flows and switches'],
  stays: kind === 'settings' ? ['The logbook and its backups, recorded flights and debriefs'] : [],
  untouched: ['The vPilot plugin: remove it from the vPilot line in Flows if you want it gone', 'Bookings, plans and filings on vAMSYS, SimBrief and VATSIM: nothing is cancelled'],
});
const view = (allowed = true): ResetView => ({
  allowed, reason: allowed ? null : 'Reset is off during a flight. Finish it, or end it on Fly, under More.',
  settings: outline('settings'), everything: outline('everything'), eraseWord: 'erase',
});

async function mount(v: ResetView) {
  const { ResetCard } = await source('/src/components/ResetCard.tsx');
  const posts: [string, string, boolean][] = [];
  const calls: ResetCalls = {
    get: async () => v,
    reset: async (kind, word, copy) => { posts.push([kind, word, copy]); return { restarting: true, copy: null }; },
  };
  document.body.innerHTML = '';
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  await act(async () => root.render(createElement(ResetCard, { calls })));
  const button = (words: string) => [...host.querySelectorAll('button')].find((b) => b.textContent === words) as HTMLButtonElement;
  const click = (b: Element) => act(async () => { (b as HTMLElement).click(); });
  return { host, root, posts, button, click };
}

test('Reset settings lists what goes, what stays and what is never touched, then restarts', async () => {
  const { host, root, posts, button, click } = await mount(view());
  await click(button('Reset settings'));
  const sheet = host.querySelector('[role="dialog"]')!;
  assert.match(sheet.querySelector('[data-part="stays"]')!.textContent!, /logbook/);
  assert.match(sheet.querySelector('[data-part="untouched"]')!.textContent!, /vPilot plugin.*nothing is cancelled/s);
  await click(sheet.querySelector('[role="checkbox"]')!);
  const go = [...sheet.querySelectorAll('button')].find((b) => b.textContent === 'Reset settings')!;
  await click(go);
  assert.deepEqual(posts, [['settings', '', true]]);
  assert.match(sheet.querySelector('[role="status"]')!.textContent!, /restarting into its first-run setup/);
  act(() => root.unmount());
});

test('Erase everything is a danger button that needs the word typed', async () => {
  const { host, root, posts, button, click } = await mount(view());
  assert.ok(button('Erase everything').classList.contains('wp-button--danger'));
  await click(button('Erase everything'));
  const sheet = host.querySelector('[role="dialog"]')!;
  assert.equal(sheet.querySelector('[data-part="stays"]'), null);
  const go = [...sheet.querySelectorAll('button')].find((b) => b.textContent === 'Erase everything') as HTMLButtonElement;
  assert.ok(go.disabled && go.classList.contains('wp-button--danger'));
  const input = sheet.querySelector<HTMLInputElement>('#reset-word')!;
  await act(async () => {
    const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
    set.call(input, 'erase');
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
  assert.ok(!go.disabled);
  await click(go);
  assert.deepEqual(posts, [['everything', 'erase', false]]);
  act(() => root.unmount());
});

test('during a flight both buttons are off and the reason is shown', async () => {
  const { host, root, button } = await mount(view(false));
  assert.ok(button('Reset settings').disabled && button('Erase everything').disabled);
  assert.match(host.textContent!, /Reset is off during a flight/);
  act(() => root.unmount());
});
