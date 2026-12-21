// "Where do I find it?" in every account sheet, the first run and the PIN: steps, a link that is https on the official
// host, and a "can't find it?" line.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { findHelp, findHosts } from './findHelp.ts';
import { act, close, render } from './testing/dom.ts';
import { openFlows } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);

const tick = () => act(async () => {});

test('every help has steps, a can\'t-find-it line, and a link that is https on an official host', () => {
  for (const [id, help] of Object.entries(findHelp)) {
    assert.ok(help.steps.length >= 1 && help.steps.length <= 2, id);
    assert.match(help.cant, /\S/, id);
    if (!help.link) continue;
    const url = new URL(help.link.url);
    assert.equal(url.protocol, 'https:', id);
    assert.ok(findHosts.includes(url.hostname), `${id}: ${url.hostname}`);
  }
  assert.equal(findHelp.pegasus.link, null);
  // Several airlines are switched in wayPoint, not chosen on vAMSYS's page each time.
  assert.equal(findHelp.vamsys.steps[1], 'Fly for several airlines? Paste any one of them. Once you are signed in, wayPoint lists them on Account and Fly to switch between.');
  assert.ok(findHelp.vamsys.steps.every((s) => !/choose there each time/.test(s)));
  assert.equal(findHelp.pin.link, null);
});

test('each account sheet shows its help, closed until pressed, with its link opening outside', async () => {
  const sheets = [['SimBrief account', 'simbrief'], ['vAMSYS account', 'vamsys'], ['VATSIM account', 'vatsim'],
    ['Flightradar24 account', 'fr24'], ['vPilot connect', 'vpilot']] as const;
  for (const [press, id] of sheets) {
    const view = loadSetup('connections');
    for (const flow of Object.values(view.flows!)) for (const l of flow) if (l.id === 'fr24') l.state = 'account';
    const page = render(load('start-empty'), { setup: view });
    await openFlows(page, id === 'fr24' ? 'Free flight' : 'vAMSYS');
    page.click(page.button(press));
    await tick();
    const help = page.find<HTMLDetailsElement>(`[role="dialog"] .wp-find-help[data-help="${id}"]`);
    assert.equal(help.open, false, id);
    assert.equal(help.querySelector('summary')!.textContent, 'Where do I find it?');
    const a = help.querySelector('a');
    if (findHelp[id].link) {
      assert.equal(a!.getAttribute('href'), findHelp[id].link!.url, id);
      assert.equal(a!.getAttribute('target'), '_blank', id);
    }
    assert.equal(help.querySelector('.wp-find-help__cant')!.textContent, findHelp[id].cant, id);
    page.unmount();
  }
});
