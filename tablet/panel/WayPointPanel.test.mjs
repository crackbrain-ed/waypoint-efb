// The panel's script as it ships, run on a stand-in for a panel of the sim's toolbar.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { script } from '../build.mjs';
import { rules } from '../testing/rules.mjs';
import { panel, tablet } from '../testing/standIn.mjs';

const built = await script(undefined, 'panel/WayPointPanel.js');
const html = readFileSync(new URL('WayPointPanel.html', import.meta.url), 'utf8');
const HOLD = ['trigger', 'FOCUS_INPUT_FIELD', 'waypoint-panel-field', '', '', '', false];
const RELEASE = ['trigger', 'UNFOCUS_INPUT_FIELD', 'waypoint-panel-field'];
const make = (how) => panel(built, html, how);

rules({
  built, make, HOLD, RELEASE, ways: ['panelInactive', 'unload'], installed: [],
  plain: ['Coherent', 'Math', 'TemplateElement', 'checkAutoload', 'clearInterval', 'document', 'fetch', 'setInterval', 'window'],
});

test('it tells the sim that it is ready once, and asks nothing before the pilot opens it', async () => {
  const t = await make();
  assert.equal(t.loaded.length, 1);
  assert.equal(t.asked.length, 0);
  assert.equal(t.timers, 0);
});

test('the room reaches down to the panel\'s edge and follows it, and a second "active" changes nothing', async () => {
  const t = await make();
  const room = t.document.getElementById('waypoint-room');
  await t.open();
  assert.equal(room.style.height, '598px');
  t.edge.bottom = 940.6;
  await t.pass(250);
  assert.equal(room.style.height, '898px');
  // Folded away, it has no height to follow.
  t.edge.bottom = 60;
  await t.pass(250);
  assert.equal(room.style.height, '898px');
  const { frame, timers } = t;
  await t.open();
  assert.equal(t.frame, frame);
  assert.equal(t.timers, timers);
});

test('risk 4: the tablet and the panel, open together, hold and give back the keyboard each by a name of its own', async () => {
  const a = await tablet(await script()), p = await make();
  await a.open();
  await p.open();
  p.say('field');
  a.ways.onClose();
  assert.deepEqual([a.sim, p.sim], [[], [HOLD]], 'closing the other gives nothing back');
  a.view.onResume();
  await a.settle();
  a.say('field');
  p.ways.panelInactive();
  a.say('nofield');
  assert.deepEqual(p.sim, [HOLD, RELEASE]);
  assert.equal(a.sim.length, 2);
  assert.notEqual(a.sim[1][2], RELEASE[2]);
});
