import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from './testing/dom.ts';
import type { UpdateView } from './state.ts';

after(close);
const { AboutCard } = await source('/src/components/AboutCard.tsx');
const { StartHeader } = await source('/src/components/Header.tsx');

function drawn(element: unknown) {
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render(element as never));
  return { host, done: () => { act(() => root.unmount()); host.remove(); } };
}

const about = (update: UpdateView | undefined, restart: () => Promise<unknown> = async () => ({ restarting: true })) =>
  drawn(createElement(AboutCard, { update, restart }));

test('About says a ready version with its Restart, which posts once', async () => {
  let restarts = 0;
  const { host, done } = about({ installed: true, ready: '1.0.2' }, async () => { restarts++; return { restarting: true }; });
  const line = host.querySelector('.wp-about__update')!;
  assert.equal(line.querySelector('p')!.textContent, 'Version 1.0.2 is ready · Restart to update');
  const button = line.querySelector('button')!;
  assert.equal(button.textContent, 'Restart');
  await act(async () => { button.click(); });
  assert.equal(restarts, 1);
  assert.equal(button.textContent, 'Restarting…');
  assert.ok(button.disabled);
  done();
});

test('A refused restart shows the reason and the button stays', async () => {
  const reason = 'wayPoint updates after the flight. Finish or cancel the flight first.';
  const { host, done } = about({ installed: true, ready: '1.0.2' }, async () => { throw new Error(reason); });
  await act(async () => { host.querySelector('button')!.click(); });
  assert.equal(host.querySelector('.wp-field__error')?.textContent, reason);
  assert.equal(host.querySelector('button')!.textContent, 'Restart');
  done();
});

test('Outside the installer About says where updates come from; installed and current it says nothing', () => {
  const zip = about({ installed: false, ready: null });
  assert.match(zip.host.querySelector('.wp-about__update')!.textContent!, /^Updates come with the installer\./);
  assert.equal(zip.host.querySelector('.wp-about__update a')!.getAttribute('href'), 'https://github.com/crackbrain-ed/waypoint-efb/releases');
  zip.done();
  for (const update of [{ installed: true, ready: null }, undefined]) {
    const quiet = about(update);
    assert.equal(quiet.host.querySelector('.wp-about__update'), null);
    quiet.done();
  }
});

test('The header place line adds a ready version quietly', () => {
  const now = '2026-01-10T10:01:00Z';
  const ready = drawn(createElement(StartHeader, { now, place: 'settings', update: { installed: true, ready: '1.0.2' } }));
  assert.equal(ready.host.querySelector('.wp-place__update')?.textContent, 'Version 1.0.2 is ready');
  ready.done();
  const none = drawn(createElement(StartHeader, { now, place: 'settings', update: { installed: true, ready: null } }));
  assert.equal(none.host.querySelector('.wp-place__update'), null);
  none.done();
});
