// Where the airline has the pilot, and what Fly says when the aircraft in MSFS stands somewhere else.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { readWords, simAirport } from './flyModel.ts';
import type { AirlineLists, Snapshot } from './state.ts';
import { routeOf } from './testing/airports.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { entry, planned } from './testing/start.ts';

after(close);
const ready: AirlineLists = JSON.parse(readFileSync(new URL('../../../tests/fixtures/airline/ready.json', import.meta.url), 'utf8'));

type Sim = { state?: Snapshot['sim']['state']; loaded?: boolean; menu?: boolean; at?: string | null };

/** Fly for the airline, which has the pilot at XEXA, with the sim as told. */
async function fly({ state = 'running', loaded = true, menu = false, at = 'XEXC' }: Sim, view: Partial<AirlineLists> = {}) {
  const snapshot = planned({ aircraft: [entry('X-EXMQ', 'Example Twinjet')], lastFlown: 'X-EXMQ', from: at ? { icao: at, source: 'sim' } : null });
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  snapshot.sim = { ...snapshot.sim, state, flightLoaded: loaded, mainMenu: menu };
  const lists = { ...ready, ...view };
  const answered = async () => lists;
  const page = render(snapshot, {
    lists: {
      read: answered, view: answered, show: answered, choose: answered,
      aircraft: async (to, callsign, departs) => ({
        ...lists,
        fleet: {
          flight: { to, callsign, departs }, at: 'ready', readAt: lists.readAt, from: 'XEXA', figures: null,
          aircraft: [{ registration: 'X-EXMQ', typeName: 'Example Twinjet', bookedByAnother: false }],
        },
      }),
    },
  });
  await act(async () => {});
  return { page, snapshot };
}

/** Picks a flight and its aircraft. */
async function pick(page: Page) {
  page.click(page.all('.fx-row[role="radio"]')[1]);
  page.click(page.find('.fx-facts .fx-chip'));
  await act(async () => {});
  page.click(page.all('.fx-ac').find((b) => b.textContent!.includes('X-EXMQ'))!);
}
const warnings = (page: Page) => page.all('.fx-here__warn, .fx-route__warn, .fx-go__sub[data-warn]').map((w) => w.textContent);

test('the row says where the airline has you, from where and when; it is not a field', async () => {
  const { page } = await fly({ at: 'XEXA' });
  assert.match(page.text('.fx-here'), /^Example Air has you atXEXA/);
  assert.match(page.text('.fx-here .wp-read-line'), /^vAMSYS:read \d\d:\d\dZRead again$/);
  assert.equal(page.all('.fx-here input, .fx-here button:not(.wp-read-line__again)').length, 0);
  assert.match(routeOf(page), /^XEXA.*where Example Air has you/);
  page.unmount();
});

test('MSFS at the same airport: nothing extra', async () => {
  const { page } = await fly({ at: 'XEXA' });
  await pick(page);
  assert.deepEqual(warnings(page), []);
  page.unmount();
});

test('MSFS at another airport: said on the row, under From and beside Dispatch, and Dispatch stays on', async () => {
  const said = 'vAMSYS has you at XEXA. Your aircraft stands at XEXC. No flight from XEXC on vAMSYS.';
  const { page } = await fly({ at: 'XEXC' });
  assert.deepEqual(warnings(page), [said, 'MSFS is at XEXC']);
  await pick(page);
  assert.deepEqual(warnings(page), [
    said, 'MSFS is at XEXC', 'Your aircraft in MSFS is at XEXC. This flight leaves from XEXA.',
  ]);
  assert.equal(page.find('.fx-dispatch').getAttribute('aria-disabled'), 'false');
  page.unmount();
});

test('no flight from there is said only of a list read whole that has none', async () => {
  const short = 'vAMSYS has you at XEXA. Your aircraft stands at XEXC.';
  for (const view of [{ cut: true }, { at: 'reading' as const }, { flights: [{ ...ready.flights[0], from: 'XEXC' }] }]) {
    const { page } = await fly({ at: 'XEXC' }, view);
    assert.equal(warnings(page)[0], short, JSON.stringify(view).slice(0, 40));
    page.unmount();
  }
});

test('MSFS off, in its menu or loading: said as where the aircraft last stood, and no warning on the flight', async () => {
  for (const sim of [{ state: 'notConnected' as const }, { menu: true }, { loaded: false }]) {
    const { page, snapshot } = await fly(sim);
    await pick(page);
    assert.equal(simAirport(snapshot), null, JSON.stringify(sim));
    assert.deepEqual(warnings(page), ['vAMSYS has you at XEXA. Your aircraft last stood at XEXC.'], JSON.stringify(sim));
    page.unmount();
  }
});

test('MSFS at no known airport: no warning, and no guess', async () => {
  for (const sim of [{ at: null }]) {
    const { page, snapshot } = await fly(sim);
    await pick(page);
    assert.equal(simAirport(snapshot), null, JSON.stringify(sim));
    assert.deepEqual(warnings(page), [], JSON.stringify(sim));
    page.unmount();
  }
});

test("not read yet: said so, with no flights; an old answer says how old it is", async () => {
  let { page } = await fly({}, { at: 'reading', from: null, readAt: null, flights: [], airline: null });
  assert.equal(page.text('.fx-here'), "vAMSYS has not been read yet, so wayPoint doesn't know where you are.");
  assert.equal(page.all('.fx-row[role="radio"]').length, 0);
  assert.deepEqual(warnings(page), []);
  page.unmount();
  ({ page } = await fly({ at: 'XEXA' }, { readAt: '2026-01-08T09:58:00Z' }));
  assert.equal(page.text('.fx-here .wp-read-line'), 'vAMSYS:read 2 days ago, may be oldRead again');
  assert.ok(page.find('.fx-here [data-old]'));
  page.unmount();
  assert.deepEqual(readWords('2026-01-10T09:58:00Z', '2026-01-10T10:00:00Z'), { words: 'read 09:58Z', old: false });
  assert.deepEqual(readWords('2026-01-09T23:58:00Z', '2026-01-10T00:02:00Z'), { words: 'read 9 Jan 23:58Z', old: false });
});
