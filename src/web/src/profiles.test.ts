// The SimBrief profile on Fly: what is offered, what is sent, what is said when the list can't be read.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { ProfilesView, Snapshot } from './state.ts';
import { airport, type } from './testing/airports.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';
import { planned } from './testing/start.ts';

after(close);
const tick = () => act(async () => {});
const dispatch = (page: Page) => page.find<HTMLButtonElement>('.fx-dispatch');

const many: ProfilesView = {
  state: 'ready', remembered: null, saved: [{ id: '9_9', name: 'My twin' }],
  listed: Array.from({ length: 20 }, (_, i) => ({ id: `10_${i}`, name: `Example Works Twin (MSFS) - version ${i}` })),
};
const asked: string[][] = [];
async function fly(answer: ProfilesView | null | ((type: string, registration: string) => ProfilesView), offer: Partial<NonNullable<Snapshot['offer']>> = {}) {
  asked.length = 0;
  const snapshot = planned({
    aircraft: [
      { registration: 'X-EXMP', aircraftType: 'XTWN', typeFrom: 'found', source: 'livery', livery: null, airline: null },
      { registration: 'X-EXMQ', aircraftType: 'XONE', typeFrom: 'found', source: 'livery', livery: null, airline: null },
    ],
    lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' }, ...offer,
  });
  const never = async () => { throw new Error('no'); };
  const page = render(snapshot, { lists: {
    read: never, view: never, show: never, choose: never, aircraft: never,
    profiles: async (type, registration) => {
      asked.push([type, registration]);
      if (!answer) throw new Error('no');
      return typeof answer === 'function' ? answer(type, registration) : answer;
    },
  } });
  await tick();
  airport(page, '#fly-to', 'XEXB');
  await tick();
  return page;
}
const cell = (page: Page) => page.all('.fx-facts > div').find((d) => d.querySelector('dt')!.textContent === 'SimBrief profile')!;
const press = async (page: Page) => {
  page.click(dispatch(page));
  await tick();
  return page.started.at(-1)!;
};

test('a type with many profiles: searched, picked, sent as the airframe and shown on the pass', async () => {
  const page = await fly(many);
  assert.deepEqual(asked, [['XTWN', 'X-EXMP']]);
  assert.equal(cell(page).querySelector('.fx-chip')!.textContent, 'Default');
  let posted = await press(page);
  assert.deepEqual([posted.airframe, posted.aircraftType, posted.keepProfile], [undefined, 'XTWN', true]);
  page.click(cell(page).querySelector('button')!);
  assert.deepEqual(page.all('#fly-profile-list .fx-acpick__group').map((g) => g.textContent), ['SimBrief profiles', 'Your saved airframes']);
  assert.equal(page.all('#fly-profile-list [role="radio"]').length, 22);
  type(page, '#fly-profile-list input', 'version 17');
  assert.deepEqual(page.all('#fly-profile-list [role="radio"]').map((r) => r.textContent), ['Default', 'Example Works Twin (MSFS) - version 17']);
  page.click(page.all('#fly-profile-list [role="radio"]')[1]);
  assert.equal(page.all('#fly-profile-list').length, 0);
  assert.equal(cell(page).querySelector('.fx-chip')!.textContent, 'Example Works Twin (MSFS) - version 17');
  posted = await press(page);
  assert.deepEqual([posted.airframe, posted.aircraftType, posted.keepProfile], ['10_17', 'XTWN', true]);
  page.unmount();
});

test('what was sent last is chosen again, and Default can be chosen over it', async () => {
  const page = await fly({ ...many, remembered: '10_3' });
  assert.match(cell(page).textContent!, /version 3/);
  assert.equal((await press(page)).airframe, '10_3');
  page.click(cell(page).querySelector('button')!);
  page.click(page.all('#fly-profile-list [role="radio"]')[0]);
  const posted = await press(page);
  assert.deepEqual([posted.airframe, posted.keepProfile], [undefined, true]);
  page.unmount();
});

test('a type without profiles says Default, with nothing to press', async () => {
  const page = await fly((type) => (type === 'XONE' ? { state: 'ready', listed: [], saved: [], remembered: null } : many), { lastFlown: 'X-EXMQ' });
  assert.equal(cell(page).querySelector('button'), null);
  assert.equal(cell(page).textContent, 'SimBrief profileDefault');
  assert.equal((await press(page)).airframe, undefined);
  page.unmount();
});

test("a list that can't be read: Default is sent, it is said, and nothing is remembered from it", async () => {
  const page = await fly({ state: 'cantRead', listed: [], saved: [], remembered: null });
  assert.match(cell(page).textContent!, /DefaultSimBrief's profiles can't be read now\./);
  const posted = await press(page);
  assert.deepEqual([posted.airframe, posted.keepProfile], [undefined, undefined]);
  page.unmount();
  const silent = await fly(null);
  assert.equal(cell(silent).querySelector('.fx-fact')!.textContent, 'Default');
  assert.equal((await press(silent)).keepProfile, undefined);
  silent.unmount();
});

test('the Generate step names the profile among its values', () => {
  const snapshot = load('plan-make');
  snapshot.flight!.simBriefProfile = 'Example Works Twin (MSFS)';
  const page = render(snapshot);
  assert.match(page.text('.ol-step'), /ProfileExample Works Twin \(MSFS\)/);
  page.unmount();
});
