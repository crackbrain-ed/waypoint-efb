// V1b.3 over the scenes of Events, Flows, the first start, Settings, the Logbook and Insights, on the PC and on a phone: what the rules of
// testing/onceInAView.ts can say, and that the core takes each press that is offered. The pages of a flight have their own checks.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { Scene } from '../testing/coverage.ts';
import { close, document } from '../testing/dom.ts';
import { flowsViews } from '../testing/flowsViews.ts';
import { pressesIn, sameTwice, viewFaults } from '../testing/onceInAView.ts';
import { onlyOnPc, openSettings, tick } from '../testing/settings.ts';
import { resetNow } from '../testing/settingsOthers.ts';
import { settingsViews } from '../testing/settingsViews.ts';

after(close);
const scenesOf = async (file: string) => ((await import(`../testing/covered/${file}.ts`)) as { default: () => Promise<Scene[]> }).default();
const drawn = (markup: string) => { const root = document.createElement('div'); root.innerHTML = markup; return root as unknown as Element; };
const parts = ['logbook', ...['home', 'you', 'aircraft', 'airports', 'evenings', 'approach', 'form', 'passport', 'answers', 'go', 'set'].map((tab) => `logbook.${tab}`)];

test('V1b.3: Events, Flows, the first start, the Logbook and Insights have no press twice, no sentence twice, and no sentence that names a press which is not there', async () => {
  let looked = 0;
  for (const file of ['events', 'flows', 'first', ...parts]) for (const { name, markup } of await scenesOf(file)) {
    // Fly has its own checks.
    if (file === 'events' && /on Fly|Dispatch runs|flights to an airport/.test(name)) continue;
    assert.deepEqual(viewFaults(drawn(markup)), [], name);
    looked++;
  }
  assert.ok(looked > 200, `${looked} views`);
});

test('V1b.3: neither has a group of Settings', async () => {
  // What each of two plugins does.
  const known = ['wayPoint starts it after MSFS is ready.'], groups = (root: Element) => [...root.querySelectorAll('.wl-row-group')];
  let looked = 0;
  const look = (root: Element, name: string) => { for (const group of groups(root)) { assert.deepEqual(viewFaults(group, known), [], `${name}: ${group.textContent!.slice(0, 40)}`); looked++; } };
  // One reason for all that could not be read is the test's own answer.
  for (const { name, markup } of await scenesOf('settings')) if (!name.includes('not read')) look(drawn(markup), name);
  for (const [name, make] of Object.entries(settingsViews)) {
    const { snapshot, view, catalogue, device, opens, others } = make(), { page, press, end } = await openSettings({ snapshot, holds: { view, catalogue, reads: [], others }, lock: { here: device ? 'device' : 'pc', pinSet: others.pin.pinSet } });
    for (const [key, id, text] of opens) if (id !== 'acct.where') await press(key, id, text);
    await tick();
    look(page.app, name);
    // V1f.25: on a device the sign stands at each row that only the PC changes and at no other, and a group with one tells once what it is.
    const own = (row: Element, what: string) => [...row.querySelectorAll(what)].some((e) => e.closest('.wl-row') === row);
    for (const row of page.app.querySelectorAll('.wl-row')) if (own(row, '.wl-setting-rows__sign')) assert.ok(device && onlyOnPc(row), `${name}: ${row.textContent}`);
    for (const group of groups(page.app)) if (/on the PC only\.|Change this on the PC\./.test(group.textContent!)) assert.ok(group.querySelector('.wl-row .wl-setting-rows__sign'), `${name}: ${group.textContent!.slice(0, 40)}`);
    end();
  }
  assert.ok(looked > 200, `${looked} groups`);
});

test('V1b.3: under one step of Flows nothing leads to the same place twice', () => {
  const flows = JSON.parse(readFileSync(new URL('../../../../design-system/line/scenes/flows.json', import.meta.url), 'utf8')) as Record<string, { flow: { steps: { id: string; link?: unknown; fix?: unknown; rows: unknown; apps?: { id: string; link?: unknown; rows: unknown }[] }[] } }>;
  assert.deepEqual(Object.keys(flows), Object.keys(flowsViews));
  for (const [name, { flow }] of Object.entries(flows)) for (const s of flow.steps) {
    assert.deepEqual(sameTwice(pressesIn([s.link, s.fix])), [], `${name}, ${s.id}, shut`);
    assert.deepEqual(sameTwice(pressesIn([s.link, s.rows])), [], `${name}, ${s.id}, open`);
    for (const a of s.apps ?? []) assert.deepEqual(sameTwice(pressesIn([a.link, a.rows])), [], `${name}, ${a.id}`);
  }
});

/** What the core refuses in this view, by the presses that are drawn and can be pressed: the reads of the events, the history, the update, the PIN and the reset. */
function refused(root: Element): string[] {
  const has = (press: string) => [...root.querySelectorAll<HTMLButtonElement>(`[data-press="${press}"]`)].some((b) => !b.disabled), text = root.textContent!, wrong: string[] = [];
  if (has('fly.signIn') && has('fly.events.read.airline')) wrong.push('the events are read while signed out');
  if (has('evt.all') && !root.querySelector('[data-v="evt.network"] [data-v="evt.read"]')) wrong.push('all events of a list that was not read');
  if (has('hist.id') && (has('hist.read') || has('hist.bring'))) wrong.push('the history is read without an ID');
  if ((has('hist.ask') || has('hist.remove')) && !root.querySelector('[data-v="hist.in"], .wl-dialog')) wrong.push('a history is removed that is not there');
  if (has('set.reset.open') && /Reset is off during a flight/.test(text)) wrong.push('a reset during a flight');
  if (root.querySelector('[data-press="set.phone.on"][aria-checked="false"]:not([disabled])') && has('set.pin.open') && /Set a PIN first/.test(text)) wrong.push('the phone is let in without a PIN');
  return wrong;
}
test('V1b.3: no view of these pages offers what the core refuses there', async () => {
  for (const file of ['events', 'first', 'settings', 'logbook', 'logbook.home']) for (const { name, markup } of await scenesOf(file)) if (!/on Fly|Dispatch runs|flights to an airport/.test(name)) assert.deepEqual(refused(drawn(markup)), [], name);
});

test('the rules find what they are for: the faults the inspection named', () => {
  const press = (id: string, text: string) => `<button class="wl-button" data-press="${id}">${text}</button>`, faults = (markup: string) => viewFaults(drawn(markup)).length;
  assert.equal(faults(`${press('evt.again', 'Check again')}<p>The list could not be read.</p>`), 0);
  assert.equal(faults(`${press('evt.again', 'Check again')}${press('evt.again', 'Check again')}`), 1);
  assert.equal(faults('<p>Nothing was read so far.</p><p>Nothing was read so far. It comes later.</p>'), 1);
  assert.equal(faults(`${press('evt.again', 'Try again')}<p>The list is old. Press Check again.</p>`), 1);
  assert.equal(faults(press('log.start', 'No flights yet. Start one.')), 1);
  assert.deepEqual(sameTwice(pressesIn({ link: { press: 'a', args: { id: 1 }, text: 'Set up' }, rows: [{ control: { press: 'a', args: { id: 1 }, text: 'Not set up' } }, { control: { press: 'a', args: { id: 2 }, text: 'Set up' } }] })), ['a {"id":1}: "Set up" and "Not set up"']);
  assert.equal(refused(drawn(`${press('fly.signIn', 'Sign in')}${press('fly.events.read.airline', 'Check again')}`)).length, 1);
  const reset = (more: string) => refused(drawn(`<button data-press="set.reset.open"${more}>Erase</button><p>${resetNow(false).reason}</p>`));
  assert.deepEqual([reset(''), reset(' disabled')], [['a reset during a flight'], []]);
  assert.ok(readFileSync(new URL('../../../WayPoint.App/ResetService.cs', import.meta.url), 'utf8').includes(`FlightOpenReason = "${resetNow(false).reason}"`), 'the reason is the core\'s');
  assert.equal(refused(drawn(`<div data-v="evt.network">${press('evt.all', 'All events')}</div>`)).length, 1);
});
