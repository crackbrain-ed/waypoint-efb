import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { CoreError } from './answer.ts';
import type { Snapshot } from './state.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { openAccount } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
const link = 'Track on VATSIM Radar';
const links = (page: Page) => page.all('button').filter((b) => b.textContent === link);
const online = load('vatsim-cruise');
const offline: Snapshot = { ...online, flight: { ...online.flight!, network: { ...online.flight!.network!, canTrack: false } } };

test('the flight header has the link beside the badge, and asks the core to open it', async () => {
  const page = render(online);
  assert.equal(page.find('.wp-flight-header__network').nextElementSibling!.textContent, link);
  page.click(page.button(link));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'track' }]);
  page.unmount();
});

test('the VATSIM account has it in its row, and tells a refusal', async () => {
  const page = render(online, { setup: loadSetup('vatsim-connections'), plan: async () => { throw new CoreError("VATSIM doesn't show you online now.", 409, 'not-online'); } });
  await openAccount(page, 'VATSIM');
  page.click(page.button(link));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'track' }]);
  assert.match(page.text('.wp-app__banner'), /doesn't show you online/);
  page.unmount();
});

test('neither place has it without canTrack, or once the core is not heard', async () => {
  for (const [snapshot, lost] of [[offline, false], [online, true]] as const) {
    const page = render(snapshot, { lost, setup: loadSetup('vatsim-connections') });
    assert.equal(links(page).length, 0);
    await openAccount(page, 'VATSIM');
    assert.equal(links(page).length, 0);
    page.unmount();
  }
});
