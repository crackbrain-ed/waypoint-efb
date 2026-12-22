// A booking open in vAMSYS: what Fly says then, where the listed flights leave from, and that none of them is booked besides it.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { AirlineLists, Snapshot } from './state.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { entry, planned } from './testing/start.ts';

after(close);
const given: AirlineLists = JSON.parse(readFileSync(new URL('../../../tests/fixtures/airline/open-booking.json', import.meta.url), 'utf8'));

/** Fly with the booking open; the airport read hours ago is XEXB, and the aircraft stands at XEXC. */
async function fly(open: Partial<NonNullable<AirlineLists['open']>> = {}, view: Partial<AirlineLists> = {}, change: (s: Snapshot) => void = () => {}) {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'Example Twinjet')], from: { icao: 'XEXC', source: 'sim' } });
  snapshot.now = '2026-01-10T10:05:00Z';
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  snapshot.sim = { ...snapshot.sim, state: 'running', flightLoaded: true, mainMenu: false };
  snapshot.airlineAirport = { icao: 'XEXB', at: '2026-01-10T04:52:00Z' };
  change(snapshot);
  const answered = async () => ({ ...given, open: { ...given.open!, ...open }, ...view });
  const page = render(snapshot, { lists: { read: answered, view: answered, show: answered, choose: answered, jumpseat: answered, aircraft: answered, open: async () => snapshot } });
  await act(async () => {});
  return page;
}
const readsAgain = (page: Page) => page.all('.fx-here button').filter((b) => /read/i.test(b.textContent!)).map((b) => b.textContent);
const presses = (page: Page) => page.all('.fx-here__acts button').map((b) => b.textContent);

test('the open booking is said with its route and its own read time, and one press opens it', async () => {
  const page = await fly();
  assert.match(page.text('.fx-here__main'), /^You have an open booking in vAMSYS\s*XEXA to XEXC/);
  assert.match(page.text('.fx-here .wp-read-line'), /read 10:00Z/);
  assert.doesNotMatch(page.text('.fx-here'), /XEXB|04:52/);
  assert.deepEqual(readsAgain(page), ['Read again']);
  assert.deepEqual(presses(page), ['Open the booking']);
  page.click(page.button('Open the booking'));
  assert.deepEqual(page.listed.at(-1), ['open']);
  page.unmount();
});

test('without its route nothing is guessed', async () => {
  const page = await fly({ from: null, to: null });
  assert.equal(page.all('.fx-here__apt').length, 0);
  assert.match(page.text('.fx-here'), /You have an open booking in vAMSYS/);
  page.unmount();
});

test('the flights leave from where the list says, by code or by name, never from the airport read before', async () => {
  for (const [open, title] of [
    [{}, 'Flights from XEXC'], [{ listCode: null }, 'Flights from Example Coast Airport'], [{ listCode: null, listName: null }, 'Flights'],
  ] as const) {
    const page = await fly(open);
    page.click(page.all('.fx-list [role="radio"]')[0]);
    assert.equal(page.text('.fx-group__head .fx-cap'), title);
    assert.doesNotMatch(page.text('.fx-pass'), /XEXB\s*Example|you at XEXB/);
    const from = page.text('.fx-route');
    assert.match(from, open && 'listName' in open ? /From: not known/ : 'listCode' in open ? /From Example Coast Airport/ : /^XEXC/);
    page.unmount();
  }
});

test('security b: the name of the page is shown as text', async () => {
  const page = await fly({ listCode: null, listName: '<img src=x onerror=1>' });
  assert.equal(page.text('.fx-group__head .fx-cap'), 'Flights from <img src=x onerror=1>');
  assert.equal(page.all('.fx-group__head img').length, 0);
  page.unmount();
});

test('security a: a flight picked then is not booked: why, and the press that opens the booking', async () => {
  const page = await fly();
  page.click(page.all('.fx-list [role="radio"]')[0]);
  assert.equal(page.button('Dispatch').getAttribute('aria-disabled'), 'true');
  assert.match(page.text('.fx-go'), /You have an open booking in vAMSYS, so wayPoint books no other flight\./);
  page.click(page.button('Dispatch'));
  assert.deepEqual(page.started, []);
  // Its aircraft can't be read either, also from the aircraft list.
  page.click(page.all('.fx-facts .fx-chip')[0]);
  assert.match(page.text('#fly-aircraft-list'), /Not read while you have an open booking\./);
  assert.ok(!page.all('#fly-aircraft-list button').some((b) => b.textContent === 'Read again'));
  // Nor is the form of an additional booking opened for its aircraft.
  assert.deepEqual(page.listed.filter(([name]) => name === 'aircraft'), []);
  page.click(page.all('.fx-go button').find((b) => b.textContent === 'Open the booking')!);
  assert.deepEqual(page.listed.at(-1), ['open']);
  page.unmount();
});

test('one press reads again in every state, also after a jumpseat, and none is offered', async () => {
  const states = ['done', 'alreadyThere', 'elsewhere', 'otherAirline', 'openedAnew', 'refused', 'unknown', 'several', 'bookingOpen', 'noButton', 'unknownPage', 'notPressed', 'noWindow', 'notDone'] as const;
  for (const at of [undefined, ...states]) {
    for (const open of [true, false]) {
      const page = await fly({}, open ? {} : { open: undefined }, (s) => { if (at) s.jumpseat = { at, icao: 'XEXC', says: 'Said.' }; });
      assert.ok(readsAgain(page).length <= 1, `${at} ${open}: ${readsAgain(page)}`);
      if (!at || at === 'done' || at === 'bookingOpen' || at === 'refused') assert.equal(readsAgain(page).length, 1, `${at} ${open}`);
      assert.ok(!presses(page).some((p) => /^Jumpseat/.test(p!)), `${at} ${open}: ${presses(page)}`);
      page.unmount();
    }
  }
});
