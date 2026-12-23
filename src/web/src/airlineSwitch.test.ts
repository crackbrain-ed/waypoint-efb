import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { airlineSays } from './flyModel.ts';
import type { AirlineIdentity, AirlineLists, AirlinesWhy, Snapshot } from './state.ts';
import { entry, planned } from './testing/start.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { openAccount } from './testing/flows.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});

const fixture = (name: string): AirlineLists =>
  JSON.parse(readFileSync(new URL(`../../../tests/fixtures/airline/${name}.json`, import.meta.url), 'utf8'));
const two = () => fixture('airlines');
const withAirline = (airline: AirlineIdentity): AirlineLists => ({ ...two(), airline });

/** Fly with the airline's lists read as the view says. */
async function fly(view: AirlineLists) {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'Example Twinjet')], from: { icao: 'XEXA', source: 'sim' } });
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  snapshot.lists = { version: view.version, at: view.at, airline: view.airline };
  const answered = async () => view;
  const page = render(snapshot, { lists: { read: answered, view: answered, show: answered, choose: answered, aircraft: answered } });
  await tick();
  return page;
}

/** The vAMSYS row in Settings, Plugins, with the airline as the snapshot says it. */
async function account(view: AirlineLists) {
  const snapshot: Snapshot = load('start-empty');
  snapshot.lists = { version: view.version, at: view.at, airline: view.airline };
  const page = render(snapshot, { setup: loadSetup('vamsys-connections') });
  await openAccount(page, 'vAMSYS');
  return page;
}

const picker = (page: Page, id: string) => page.find<HTMLButtonElement>(`#${id}`);

test('two airlines: a pick list on Account and on Fly, each name and code, the active one chosen', async () => {
  const onFly = await fly(two());
  assert.equal(onFly.text('#fly-airline-v'), 'Example Air · XEXA');
  // The choice is the account's, not one window's.
  assert.equal(onFly.text('#fly-airline-note'), 'Switching changes the airline in every vAMSYS window you have open.');
  onFly.click(picker(onFly, 'fly-airline'));
  await tick();
  const options = onFly.all('#fly-airline-pop [role=option]');
  assert.deepEqual(options.map((o) => [o.textContent, o.getAttribute('aria-selected')]), [['Example Air · XEXA', 'true'], ['Sample Air · XEXB', 'false']]);
  // Picking the active one does nothing; the other sends its id and the name that was shown.
  onFly.click(options[0] as HTMLElement);
  await tick();
  assert.equal(onFly.listed.filter(([name]) => name === 'switchAirline').length, 0);
  onFly.click(picker(onFly, 'fly-airline'));
  await tick();
  onFly.click(onFly.all('#fly-airline-pop [role=option]')[1] as HTMLElement);
  await tick();
  assert.deepEqual(onFly.listed.filter(([name]) => name === 'switchAirline'), [['switchAirline', '902', 'Sample Air']]);
  onFly.unmount();

  const onAccount = await account(two());
  assert.equal(onAccount.text('#airline-pick-l'), 'Airline');
  assert.equal(onAccount.text('#airline-pick-v'), 'Example Air · XEXA');
  assert.equal(onAccount.text('#airline-pick-note'), 'Switching changes the airline in every vAMSYS window you have open.');
  assert.equal(onAccount.all('button').filter((b) => b.textContent === 'Change airline').length, 0);
  onAccount.unmount();
});

test('one airline: its name and no control', async () => {
  const one = fixture('one-airline');
  const onFly = await fly(one);
  assert.equal(onFly.all('#fly-airline').length, 0);
  assert.equal(onFly.text('.fx-here__cap'), 'Example Air has you at');
  onFly.unmount();
  const onAccount = await account(one);
  assert.equal(onAccount.text('#airline-name'), 'Airline: Example Air');
  assert.equal(onAccount.all('#airline-pick').length, 0);
  assert.equal(onAccount.all('#airline-pick-note').length, 0);
  assert.equal(onAccount.all('#airline-says').length, 0);
  onAccount.unmount();
});

const whys: [AirlinesWhy, string][] = [
  ['noCards', "vAMSYS's airline page shows no airline card."],
  ['badCard', 'an airline card lacks its name, code or id.'],
  ['noPick', 'an airline card has no pick button wayPoint knows.'],
  ['notShown', 'vAMSYS did not show its airline page.'],
];

test('an airline page wayPoint cannot read: its reason, nothing pressed, Open the window, and no list', async () => {
  for (const [why, words] of whys) {
    const view = withAirline({ name: 'Example Air', from: 'operator', choices: null, why });
    const said = `wayPoint can't read your airlines: ${words} Nothing was pressed.`;
    const onFly = await fly(view);
    assert.equal(onFly.all('#fly-airline').length, 0);
    assert.equal(onFly.text('#fly-airline-says'), `${said} Open the window`);
    onFly.click(onFly.button('Open the window'));
    await tick();
    assert.deepEqual(onFly.listed.at(-1), ['choose']);
    onFly.unmount();
    const onAccount = await account(view);
    assert.equal(onAccount.text('#airline-says'), `${said}Open the window`);
    assert.equal(onAccount.all('#airline-pick').length, 0);
    onAccount.unmount();
  }
});

test('a switch says how it went: a booking open, can not tell, not confirmed, not listed', () => {
  const switched = (at: NonNullable<AirlineIdentity['switch']>['at'], name = 'Sample Air') =>
    airlineSays({ ...two().airline!, switch: { at, name } }).words;
  assert.equal(switched('working'), 'Switching to Sample Air…');
  assert.equal(switched('done'), 'vAMSYS now has you at Sample Air.');
  assert.equal(switched('bookingOpen'), 'You have an open booking in vAMSYS. wayPoint does not switch airlines while one is open.');
  assert.equal(switched('bookingUnknown'), "wayPoint can't tell whether a booking is open in vAMSYS, so it did not switch.");
  assert.equal(switched('notConfirmed'), "wayPoint pressed Sample Air, but vAMSYS did not confirm it. wayPoint can't tell which airline is active. Read again.");
  assert.equal(switched('notPressed'), 'wayPoint could not make the press in vAMSYS. Nothing was pressed.');
  assert.equal(airlineSays({ ...two().airline!, switch: { at: 'notPressed', name: 'Sample Air' } }).window, true);
  assert.equal(switched('notListed'), 'vAMSYS no longer lists Sample Air as it was shown. Nothing was pressed.');
  const list = two().airline!.list!.map((c) => ({ ...c, current: false }));
  assert.equal(airlineSays({ ...two().airline!, name: null, list }).words, "wayPoint can't tell which of your airlines is active.");
  assert.equal(airlineSays({ ...two().airline!, changed: true }).words, 'The airline was changed in vAMSYS. Reading again.');
});

test('a booking open: the words on Fly and on Account', async () => {
  const view = withAirline({ ...two().airline!, switch: { at: 'bookingOpen', name: 'Sample Air' } });
  const words = 'You have an open booking in vAMSYS. wayPoint does not switch airlines while one is open.';
  const onFly = await fly(view);
  assert.equal(onFly.text('#fly-airline-says'), words);
  onFly.unmount();
  const onAccount = await account(view);
  assert.equal(onAccount.text('#airline-says'), words);
  onAccount.unmount();
});

test('while a switch or a reading runs nothing can be picked', async () => {
  for (const view of [withAirline({ ...two().airline!, switch: { at: 'working', name: 'Sample Air' } }), { ...two(), at: 'reading' as const }]) {
    const onFly = await fly(view);
    assert.equal(picker(onFly, 'fly-airline').disabled, true);
    onFly.unmount();
    const onAccount = await account(view);
    assert.equal(picker(onAccount, 'airline-pick').disabled, true);
    onAccount.unmount();
  }
  const onFly = await fly(two());
  assert.equal(picker(onFly, 'fly-airline').disabled, false);
  onFly.unmount();
});

test('an airline name with markup is shown as text', async () => {
  const name = '<img src=x onerror=alert(1)>Example Air';
  const view = withAirline({
    name, from: 'select', choices: 2,
    list: [{ id: '901', name, prefix: 'XEXA', current: true }, { id: '902', name: '<b>Sample Air</b>', prefix: 'XEXB', current: false }],
    switch: { at: 'done', name },
  });
  for (const page of [await fly(view), await account(view)]) {
    assert.equal(page.app.querySelectorAll('img[src="x"]').length, 0);
    assert.ok(!page.app.innerHTML.includes('<img src=x') && !page.app.innerHTML.includes('<b>Sample Air</b>'));
    assert.ok(page.app.textContent!.includes(`vAMSYS now has you at ${name}.`));
    page.unmount();
  }
});
