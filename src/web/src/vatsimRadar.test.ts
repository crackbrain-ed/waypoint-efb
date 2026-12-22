import assert from 'node:assert/strict';
import { after, test } from 'node:test';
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

test('the network mark has the link in its menu, and asks the core to open it', async () => {
  const page = render(online);
  assert.ok(page.find<HTMLElement>('#network').hidden);
  page.click('.ol-net');
  page.click(page.button(link));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'track' }]);
  page.unmount();
});

test('the header has it not without canTrack, or once the core is not heard, and the account never', async () => {
  for (const [snapshot, lost] of [[offline, false], [online, true], [online, false]] as const) {
    const page = render(snapshot, { lost, setup: loadSetup('vatsim-connections') });
    assert.equal(links(page).length, snapshot === online && !lost ? 1 : 0);
    await openAccount(page, 'VATSIM');
    assert.equal(links(page).length, 0);
    page.unmount();
  }
});
