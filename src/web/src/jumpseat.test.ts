// The jumpseat in Fly's row: when it is offered, what each state says, and that each has a next press.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { simNear } from './flyModel.ts';
import { hereRow } from './jumpseat.ts';
import type { AirlineLists, JumpseatAt, JumpseatView, Snapshot } from './state.ts';
import { press, type } from './testing/airports.ts';
import { act, close, render } from './testing/dom.ts';
import { planned } from './testing/start.ts';

after(close);
const ready: AirlineLists = JSON.parse(readFileSync(new URL('../../../tests/fixtures/airline/ready.json', import.meta.url), 'utf8'));

/** Fly for the airline, which has the pilot at XEXA; the aircraft is at XEXC unless told. */
async function fly(jumpseat?: JumpseatView, { from = { icao: 'XEXC', source: 'sim' }, near, view = {}, sim = {}, held }: {
  from?: { icao: string; source: 'sim' | 'lastFlight' } | null; near?: string[]; view?: Partial<AirlineLists>; sim?: Partial<Snapshot['sim']>;
  /** What the core holds of the lists, asked each time: for a test that reads them again. */
  held?: () => AirlineLists;
} = {}) {
  const snapshot = planned({ aircraft: [], from, near: near ?? (from?.source === 'sim' ? [from.icao] : []) });
  snapshot.setup = { ...snapshot.setup, airline: 'saved', vatsim: 'saved', featured: 'vamsysVatsim', bookForMe: true };
  snapshot.sim = { ...snapshot.sim, state: 'running', flightLoaded: true, mainMenu: false, ...sim };
  if (jumpseat) snapshot.jumpseat = jumpseat;
  const answered = async () => (held ? held() : { ...ready, ...view });
  const page = render(snapshot, { lists: { read: answered, view: answered, show: answered, choose: answered, jumpseat: answered } });
  await act(async () => {});
  return { page, snapshot };
}
type Page = Awaited<ReturnType<typeof fly>>['page'];
const presses = (page: Page) => page.all('.fx-here__acts button').map((b) => b.textContent);
const jumpseats = (page: Page) => page.listed.filter(([name]) => name === 'jumpseat');

test('offered by name where the aircraft stands in the running sim, and sent on the press alone', async () => {
  const { page } = await fly();
  assert.ok(page.text('.fx-here__warn').startsWith('vAMSYS has you at XEXA. Your aircraft stands at XEXC.'), page.text('.fx-here__warn'));
  assert.deepEqual(presses(page), ['Jumpseat to XEXC', 'Another airport']);
  assert.deepEqual(jumpseats(page), []);
  page.click(page.button('Jumpseat to XEXC'));
  assert.deepEqual(jumpseats(page), [['jumpseat', 'XEXC', false]]);
  page.unmount();
});

test('a position saved from an earlier session is no position: the airport alone, nothing warned of or offered', async () => {
  for (const [sim, why] of [
    [{ state: 'off' }, 'MSFS is not running yet.'],
    [{ state: 'notConnected' }, "wayPoint can't tell where your aircraft stands."],
    [{ mainMenu: true }, "wayPoint can't tell where your aircraft stands."],
    [{ flightLoaded: false }, "wayPoint can't tell where your aircraft stands."],
  ] as const) {
    const { page } = await fly(undefined, { from: { icao: 'XEXC', source: 'sim' }, sim });
    const at = JSON.stringify(sim);
    assert.equal(page.all('.fx-here__warn').length, 0, at);
    assert.equal(page.all('.fx-here__hint').length, 0, at);
    assert.ok(!page.text('.fx-here').includes('XEXC'), at);
    assert.deepEqual(presses(page), ['Jumpseat to another airport'], at);
    page.click(page.button('Jumpseat to another airport'));
    assert.equal((page.find('#fly-jumpseat') as HTMLInputElement).value, '', at);
    assert.equal(page.text('#fly-jumpseat-note'), why, at);
    assert.equal((page.button('Jumpseat') as HTMLButtonElement).disabled, true, at);
    page.unmount();
  }
});

test('not offered at the same airport, before the flights are read, nor for another kind of flight', async () => {
  for (const given of [{ from: { icao: 'XEXA', source: 'sim' } as const }, { view: { at: 'reading' as const } }, { view: { at: 'noAnswer' as const } }]) {
    const { page } = await fly(undefined, given);
    assert.deepEqual(presses(page), [], JSON.stringify(given));
    page.unmount();
  }
  const { page } = await fly();
  page.click(page.all('[role="radio"]').find((b) => /SimBrief/.test(b.textContent!))!);
  assert.equal(page.all('.fx-here').length, 0);
  page.unmount();
});

test('where the list names no airport the way on is to read it again, not a jumpseat', async () => {
  for (const jumpseat of [undefined, said('done')]) {
    for (const from of [{ icao: 'XEXC', source: 'sim' } as const, null]) {
      const { page, snapshot } = await fly(jumpseat, { from, view: { from: null, flights: [] } });
      // Where vAMSYS had the pilot is known from before.
      act(() => page.update({ ...snapshot, airlineAirport: { icao: 'XEXA', at: snapshot.now } }));
      // The read line has the press; a second one would do the same.
      assert.deepEqual(presses(page), []);
      assert.equal(page.all('#fly-jumpseat').length, 0);
      page.click(page.button('Read again: vAMSYS'));
      assert.deepEqual(page.listed.at(-1), ['read', true]);
      page.unmount();
    }
  }
});

test('nor does a jumpseat that stopped offer another where the list names no airport', async () => {
  const left: [JumpseatAt, string[]][] = [['refused', ['Look at vAMSYS', 'Read vAMSYS again']], ['notOffered', ['Open vAMSYS', 'Read vAMSYS again']],
    ['notLoaded', ['Read vAMSYS again']], ['notSaved', ['Read vAMSYS again']], ['limited', ['Read vAMSYS again']]];
  for (const [at, words] of left) {
    const { page } = await fly({ ...said(at), until: null }, { view: { from: null, flights: [] } });
    assert.deepEqual(presses(page), words, at);
    page.unmount();
  }
});

test('another airport is typed in the same row and has its own press', async () => {
  const { page } = await fly();
  page.click(page.button('Another airport'));
  assert.ok(page.find('.fx-here #fly-jumpseat'));
  // Nothing typed: the press names none and does nothing.
  assert.equal((page.button('Jumpseat') as HTMLButtonElement).disabled, true);
  type(page, '#fly-jumpseat', 'XEXD');
  press(page, '#fly-jumpseat', 'Enter');
  assert.deepEqual(jumpseats(page), []);
  page.click(page.button('Jumpseat to XEXD'));
  assert.deepEqual(jumpseats(page), [['jumpseat', 'XEXD', false]]);
  // Where vAMSYS has the pilot already there is nothing to press.
  type(page, '#fly-jumpseat', 'XEXA');
  assert.equal((page.button('Jumpseat to XEXA') as HTMLButtonElement).disabled, true);
  page.unmount();
});

test('where the aircraft is, is not known: the airport alone, and a quiet press opens the field', async () => {
  for (const [from, sim, why] of [
    [null, { state: 'off' }, 'MSFS is not running yet.'],
    [null, {}, "wayPoint can't tell where your aircraft stands."],
    // The last landing is not where the aircraft is: never warned of, never offered.
    [{ icao: 'XEXC', source: 'lastFlight' }, { state: 'off' }, 'MSFS is not running yet.'],
  ] as const) {
    const { page } = await fly(undefined, { from, sim });
    const at = JSON.stringify(from);
    assert.equal(page.text('.fx-here__apt').startsWith('XEXA'), true, at);
    assert.equal(page.all('.fx-here__says').length, 0, at);
    assert.equal(page.all('.fx-here__warn').length, 0, at);
    assert.equal(page.all('#fly-jumpseat').length, 0, at);
    assert.ok(!page.text('.fx-here').includes(why), at);
    assert.deepEqual(presses(page), ['Jumpseat to another airport'], at);
    page.click(page.button('Jumpseat to another airport'));
    // Open: empty, the press waits for an airport, and why wayPoint can't offer one is said in the field.
    assert.equal((page.find('#fly-jumpseat') as HTMLInputElement).value, '', at);
    assert.equal(page.text('#fly-jumpseat-note'), why, at);
    assert.equal((page.button('Jumpseat') as HTMLButtonElement).disabled, true, at);
    assert.ok(!presses(page).includes('Jumpseat to XEXC'), at);
    // The last landing is a quiet hint at most, never a warning and never the field's airport.
    assert.equal(page.all('.fx-here__hint').length, from ? 1 : 0, at);
    if (from) assert.equal(page.text('.fx-here__hint'), 'You landed last at XEXC.', at);
    type(page, '#fly-jumpseat', 'XEXD');
    press(page, '#fly-jumpseat', 'Enter');
    assert.deepEqual(jumpseats(page), [], at);
    page.click(page.button('Jumpseat to XEXD'));
    assert.deepEqual(jumpseats(page), [['jumpseat', 'XEXD', false]], at);
    page.unmount();
  }
});

test('a real mismatch still warns: the sim at XEXB, vAMSYS at XEXA', async () => {
  const { page } = await fly(undefined, { from: { icao: 'XEXB', source: 'sim' } });
  assert.ok(page.text('.fx-here__warn').startsWith('vAMSYS has you at XEXA. Your aircraft stands at XEXB.'), page.text('.fx-here__warn'));
  assert.deepEqual(presses(page), ['Jumpseat to XEXB', 'Another airport']);
  page.click(page.button('Jumpseat to XEXB'));
  assert.deepEqual(jumpseats(page), [['jumpseat', 'XEXB', false]]);
  page.unmount();
});

test('several airports near the aircraft: none is guessed, and vAMSYS\'s among them is no mismatch', async () => {
  // The core gives no From then; should a last landing come, it is not offered, nor even said, while the sim has a flight loaded.
  for (const near of [['XEXA', 'XEXB'], ['XEXB', 'XEXC']]) {
    const { page } = await fly(undefined, { from: { icao: 'XEXD', source: 'lastFlight' }, near });
    const at = near.join(' ');
    assert.equal(page.all('.fx-here__warn').length, 0, at);
    assert.equal(page.all('.fx-here__hint').length, 0, at);
    assert.ok(!page.text('.fx-here').includes('XEXD'), at);
    assert.deepEqual(presses(page), ['Jumpseat to another airport'], at);
    page.unmount();
  }
});

test('the sim in its menu, or with no flight loaded, has no airports near', async () => {
  for (const sim of [{ mainMenu: true }, { flightLoaded: false }]) {
    const { page, snapshot } = await fly(undefined, { from: null, near: ['XEXA'], sim });
    assert.deepEqual(simNear(snapshot), [], JSON.stringify(sim));
    page.unmount();
  }
  const { page, snapshot } = await fly(undefined, { from: null, near: ['XEXA', 'XEXB'] });
  assert.deepEqual(simNear(snapshot), ['XEXA', 'XEXB']);
  page.unmount();
});

test("the row's decisions", () => {
  const base = { ready: true, unsure: false, here: 'XEXA', live: null, landed: null, opened: false, simOff: true, after: null };
  const shut = { offer: null, field: false, opener: null, cantTell: null, landed: null };
  // No live position: the airport alone. The last landing is a hint only.
  for (const landed of [null, 'XEXB']) {
    assert.deepEqual(hereRow({ ...base, landed }), { ...shut, opener: 'Jumpseat to another airport', landed });
    assert.deepEqual(hereRow({ ...base, landed, opened: true }), { ...shut, field: true, opener: 'Jumpseat to another airport', cantTell: 'MSFS is not running yet.', landed });
    assert.equal(hereRow({ ...base, landed, opened: true, simOff: false }).cantTell, "wayPoint can't tell where your aircraft stands.");
  }
  // The last landing where vAMSYS has the pilot already: no hint.
  assert.equal(hereRow({ ...base, landed: 'XEXA' }).landed, null);
  // A real mismatch in the running sim is offered by name; no can't-tell, no hint.
  assert.deepEqual(hereRow({ ...base, live: 'XEXB', landed: 'XEXD' }), { ...shut, offer: { icao: 'XEXB', source: 'sim' }, opener: 'Another airport' });
  assert.equal(hereRow({ ...base, live: 'XEXB', opened: true }).cantTell, null);
  // At the same airport, nothing; nor when vAMSYS's airport is one of those near.
  assert.deepEqual(hereRow({ ...base, live: 'XEXA' }), shut);
  assert.deepEqual(hereRow({ ...base, live: 'XEXB', near: ['XEXA', 'XEXB'] }), shut);
  // Several near, vAMSYS's among them or not: none is offered, and the last landing is no hint while the sim has a flight.
  for (const near of [['XEXA', 'XEXB'], ['XEXB', 'XEXC']])
    assert.deepEqual(hereRow({ ...base, near, simFlight: true, landed: 'XEXD', simOff: false }), { ...shut, opener: 'Jumpseat to another airport' });
  // Not read yet, or a jumpseat at work: nothing of this, and no can't-tell even when the field was opened before.
  assert.deepEqual(hereRow({ ...base, ready: false }), shut);
  assert.deepEqual(hereRow({ ...base, ready: false, opened: true, landed: 'XEXB' }), shut);
  assert.deepEqual(hereRow({ ...base, ready: false, opened: true, after: 'working' }), shut);
  // Another airport after vAMSYS did not take the jumpseat: the field, and why no airport is offered.
  for (const after of ['refused', 'notOffered'] as const) {
    assert.deepEqual(hereRow({ ...base, ready: false, opened: true, after }), { ...shut, field: true, cantTell: 'MSFS is not running yet.' });
    assert.equal(hereRow({ ...base, ready: false, opened: true, after, live: 'XEXB' }).cantTell, null);
    assert.deepEqual(hereRow({ ...base, ready: false, unsure: true, opened: true, after }), shut);
  }
});

test("after a jumpseat vAMSYS did not take, Another airport with no position says why no airport is offered", async () => {
  for (const at of ['refused', 'notOffered'] as const) {
    for (const [sim, why] of [[{ state: 'off' }, 'MSFS is not running yet.'], [{}, "wayPoint can't tell where your aircraft stands."]] as const) {
      const { page } = await fly(said(at), { from: null, sim });
      page.click(page.button('Another airport'));
      assert.equal((page.find('#fly-jumpseat') as HTMLInputElement).value, '', at);
      assert.equal(page.text('#fly-jumpseat-note'), why, at);
      page.unmount();
    }
  }
});

test('the lists read again shut the field: it does not come back with the airport typed before', async () => {
  let held: AirlineLists = { ...ready, version: 'one' };
  const { page, snapshot } = await fly(undefined, { from: null, held: () => held });
  page.click(page.button('Jumpseat to another airport'));
  type(page, '#fly-jumpseat', 'XEXD');
  press(page, '#fly-jumpseat', 'Enter');
  assert.ok(presses(page).includes('Jumpseat to XEXD'));
  for (const [version, at] of [['two', 'reading'], ['three', 'ready']] as const) {
    held = { ...ready, version, at };
    act(() => page.update({ ...structuredClone(snapshot), lists: { version, at: null } }));
    await act(async () => {});
  }
  assert.equal(page.all('#fly-jumpseat').length, 0);
  assert.deepEqual(presses(page), ['Jumpseat to another airport']);
  page.click(page.button('Jumpseat to another airport'));
  assert.equal((page.find('#fly-jumpseat') as HTMLInputElement).value, '');
  assert.equal((page.button('Jumpseat') as HTMLButtonElement).disabled, true);
  page.unmount();
});

const states: Record<JumpseatAt, [words: string, presses: string[]]> = {
  working: ['Jumpseating to XEXC in vAMSYS…', ['Show the window']],
  signedOut: ['You are not signed in to vAMSYS. Sign in in the window: wayPoint reads your flights again after that.', ['Sign in to vAMSYS']],
  robotCheck: ['vAMSYS asks whether you are a person. Answer it in the window; wayPoint goes on by itself.', ['Open the window']],
  chooseAirline: ['vAMSYS asks which airline.', ['Choose the airline']],
  reading: ['Reading where vAMSYS has you…', []],
  noAnswer: ['wayPoint pressed Submit and vAMSYS has not answered. Reading where vAMSYS has you…', []],
  // The fixture's list has the pilot at XEXA still; the offer stands beside these two.
  done: ['vAMSYS has you at XEXC now.', ['Jumpseat to XEXC', 'Another airport']],
  alreadyThere: ['vAMSYS has you at XEXC already.', ['Jumpseat to XEXC', 'Another airport']],
  otherAirline: ["vAMSYS is open at another airline, or wayPoint can't tell which, so it pressed nothing. It reads your flights again.", ['Jumpseat to XEXC', 'Another airport', 'Look at vAMSYS']],
  openedAnew: ['vAMSYS was opened for an airline anew, so wayPoint pressed nothing. Check the airport and press again.', ['Jumpseat to XEXC', 'Another airport']],
  elsewhere: ['vAMSYS has you at XEXB, not XEXA, so wayPoint pressed nothing.', ['Jumpseat to XEXC', 'Another airport']],
  notDone: ['vAMSYS still has you at XEXA. The jumpseat did not go through.', ['Jumpseat to XEXC', 'Look at vAMSYS']],
  refused: ['vAMSYS says: <b>not</b> *today*', ['Jumpseat to XEXC', 'Look at vAMSYS', 'Read vAMSYS again', 'Another airport']],
  unknown: ['wayPoint pressed Submit but could not read where vAMSYS has you now. It will not press again before it knows.', ['Read vAMSYS again', 'Look at vAMSYS']],
  noAirport: ['vAMSYS does not say where you are. Look there before you jumpseat again.', ['Look at vAMSYS', 'It did not go through']],
  notOffered: ['vAMSYS offers no jumpseat to XEXC. Example Air may not serve it.', ['Another airport', 'Open vAMSYS']],
  several: ['vAMSYS shows more than one XEXC. Pick it in the window and press Submit there.', ['Read vAMSYS again']],
  bookingOpen: ['You have a booking open in vAMSYS, so it offers no jumpseat. Finish that flight first, then press Read vAMSYS again.', ['Read vAMSYS again', 'Look at vAMSYS']],
  noButton: ['vAMSYS shows no Jumpseat button. Example Air may not offer jumpseats.', ['Read vAMSYS again', 'Look at vAMSYS']],
  unknownPage: ["wayPoint doesn't know this page of vAMSYS, so it pressed nothing. Jumpseat in the window yourself, then press Read vAMSYS again.", ['Read vAMSYS again']],
  notPressed: ['wayPoint could not make the press in vAMSYS. Nothing was pressed.', ['Try again', 'Look at vAMSYS']],
  notLoaded: ['vAMSYS did not answer, so wayPoint pressed nothing.', ['Try again']],
  notSaved: ["wayPoint can't save right now, so it pressed nothing.", ['Try again']],
  limited: ['wayPoint has asked vAMSYS as often as it may for now. Try again at 10:20Z.', []],
  noWindow: ["wayPoint can't open its window on this PC. Jumpseat on vAMSYS in your browser, then press Read vAMSYS again.", ['Read vAMSYS again']],
};
const said = (at: JumpseatAt): JumpseatView => ({
  at, icao: 'XEXC', ...(at === 'refused' ? { says: '<b>not</b> *today*' } : at === 'elsewhere' ? { says: states.elsewhere[0] } : at === 'limited' ? { says: states.limited[0], until: '2099-01-10T10:20:00Z' } : {}),
});

test('every state says what happened and has its presses; only these offer a jumpseat', async () => {
  for (const [at, [words, acts]] of Object.entries(states) as [JumpseatAt, [string, string[]]][]) {
    const { page } = await fly(said(at));
    assert.equal(page.text('.fx-here__says'), words, at);
    assert.deepEqual(presses(page), acts, at);
    // A message of vAMSYS's is text, whatever is in it.
    if (at === 'refused') assert.equal(page.all('.fx-here__says b').length, 0);
    page.unmount();
  }
});

test('each press does what it says', async () => {
  for (const [at, name, does] of [
    ['working', 'Show the window', ['show']], ['signedOut', 'Sign in to vAMSYS', ['show']], ['robotCheck', 'Open the window', ['show']], ['chooseAirline', 'Choose the airline', ['show']],
    ['unknown', 'Read vAMSYS again', ['read', true]], ['unknown', 'Look at vAMSYS', ['open']], ['several', 'Read vAMSYS again', ['read', true]],
    ['noAirport', 'It did not go through', ['jumpseat', 'XEXC', true]], ['notSaved', 'Try again', ['jumpseat', 'XEXC', false]], ['notDone', 'Jumpseat to XEXC', ['jumpseat', 'XEXC', false]],
    ['notOffered', 'Open vAMSYS', ['open']], ['refused', 'Read vAMSYS again', ['read', true]], ['refused', 'Jumpseat to XEXC', ['jumpseat', 'XEXC', false]],
  ] as [JumpseatAt, string, unknown[]][]) {
    const { page } = await fly(said(at));
    page.click(page.button(name));
    assert.deepEqual(page.listed.at(-1), does, `${at}: ${name}`);
    page.unmount();
  }
  for (const at of ['notOffered', 'refused'] as const) {
    const { page } = await fly(said(at));
    page.click(page.button('Another airport'));
    assert.ok(page.find('#fly-jumpseat'), at);
    // One press to jumpseat, and it goes where the field says.
    assert.equal(presses(page).filter((p) => p!.startsWith('Jumpseat')).length, 1, at);
    page.unmount();
  }
});

test("wayPoint's own limit gives the press back with its time", async () => {
  for (const at of ['limited', 'notDone', 'refused'] as const) {
    const { page, snapshot } = await fly({ ...said(at), until: '2099-01-10T10:20:00Z' });
    assert.ok(!presses(page).includes('Jumpseat to XEXC'), at);
    act(() => page.update({ ...snapshot, now: '2099-01-10T10:20:00Z' }));
    assert.ok(presses(page).includes('Jumpseat to XEXC'), at);
    page.unmount();
  }
});

test('a result that is not known is said where the flights are not shown', async () => {
  const { page } = await fly(said('unknown'), { view: { at: 'noAnswer', flights: [] } });
  assert.ok(page.find('.fx-book'));
  assert.deepEqual(presses(page), ['Read vAMSYS again', 'Look at vAMSYS']);
  page.unmount();
});
