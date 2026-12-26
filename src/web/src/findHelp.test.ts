// "Where do I find it?" in every row of an account, on vPilot's line, in the first run and the PIN: steps, a link that is https on the official
// host, and a "can't find it?" line.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { findHelp, findLink } from './findHelp.ts';
import { helps } from './testing/plugins.ts';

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

test('V1b: the PIN is asked on the PC too, and the way without it is the one at the tray, by the words that stand there', () => {
  const { steps, cant } = findHelp('pin')!, tray = readFileSync(new URL('../../WayPoint.App/TrayMenu.cs', import.meta.url), 'utf8');
  assert.match(steps[1], /on this PC when wayPoint starts/);
  assert.match(tray, /items\.Add\(\("Remove PIN"/);
  assert.match(cant, /Remove PIN/);
  // A new PIN wants the old one: that is no way for who forgot it.
  assert.doesNotMatch(cant, /[Ss]et a new/);
});
