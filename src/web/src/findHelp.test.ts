// "Where do I find it?" in every row of an account, on vPilot's line, in the first run and the PIN: steps, a link that is https on the official
// host, and a "can't find it?" line.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { findHelp, findLink } from './findHelp.ts';
import { act, close, render } from './testing/dom.ts';
import { openAccount, openFlows } from './testing/flows.ts';
import { helps } from './testing/plugins.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);

const tick = () => act(async () => {});

test('every help has steps, a can\'t-find-it line, and a link that is https on an official host', () => {
  for (const [id, help] of Object.entries(helps())) {
    assert.ok(help.steps.length >= 1 && help.steps.length <= 2, id);
    assert.match(help.cant, /\S/, id);
    assert.deepEqual(findHelp(id), help, id);
    assert.deepEqual(findLink(help), help.link ? { url: help.link, words: help.words } : null, id);
    if (help.link) assert.equal(new URL(help.link).protocol, 'https:', id);
  }
  const { pegasus, vamsys } = helps();
  assert.equal(findLink(pegasus), null);
  // Several airlines are switched in wayPoint, not chosen on vAMSYS's page each time.
  assert.equal(vamsys.steps[1], 'Fly for several airlines? Paste any one of them. Once you are signed in, wayPoint lists them in Settings, Accounts, and on Fly to switch between.');
  assert.ok(vamsys.steps.every((s) => !/choose there each time/.test(s)));
  assert.equal(findHelp('pin')!.link, undefined);
  assert.equal(findHelp('example'), null);
});

test('each account and vPilot\'s line show their help, closed until pressed, with its link opening outside', async () => {
  const places = [['SimBrief', 'simbrief'], ['vAMSYS', 'vamsys'], ['VATSIM', 'vatsim'], ['Flightradar24', 'fr24'], ['vPilot', 'vpilot']] as const;
  for (const [name, id] of places) {
    const view = loadSetup('connections');
    for (const flow of Object.values(view.flows!)) for (const l of flow) if (l.id === 'fr24') l.state = 'account';
    const page = render(load('start-empty'), { setup: view });
    if (name === 'vPilot') {
      await openFlows(page);
      page.click(page.button('Change vPilot'));
      await tick();
    } else await openAccount(page, name);
    const help = page.find<HTMLDetailsElement>(`.wp-flow-step__panel .wp-find-help[data-help="${id}"]`);
    assert.equal(help.open, false, id);
    assert.equal(help.querySelector('summary')!.textContent, 'Where do I find it?');
    const a = help.querySelector('a');
    const said = helps()[id];
    if (said.link) {
      assert.equal(a!.getAttribute('href'), said.link, id);
      assert.equal(a!.getAttribute('target'), '_blank', id);
    }
    assert.equal(help.querySelector('.wp-find-help__cant')!.textContent, said.cant, id);
    page.unmount();
  }
});
