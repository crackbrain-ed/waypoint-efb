// The booking that is gone, or is another one, as the tracker starts: one question with one filled button, and the figures of the loading away
// exactly while it is asked.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { BookingStanding, Snapshot } from '../../state.ts';
import { standing } from '../../testing/dispatchViews.ts';
import { close, document, media, window } from '../../testing/dom.ts';
import { openLine, tick } from '../../testing/aroundViews.ts';
import { GUARD_MS } from './useAsked.ts';

after(close);
afterEach(() => { media.phone = false; });
const all = (selector: string) => [...document.querySelectorAll<HTMLButtonElement>(selector)];
const there = (press: string) => all(`[data-press="${press}"]`)[0];
const presses = () => ['dis.bookAgain', 'dis.flyBooking', 'dis.withoutBooking', 'dis.skip', 'dis.done', 'fly.openTracker'].filter(there);
const filled = () => all('.wl-app-shell__stage .wl-button').filter((b) => !/wl-button--(quiet|link)/.test(b.className)).map((b) => b.dataset.press);
const said = () => document.querySelector('.wl-app-shell__stage')!.textContent!;
const FIGURES = ['std.pax', 'std.fuel', 'std.cargo', 'std.rwy'], figures = () => FIGURES.filter((wire) => document.querySelector(`[data-v="${wire}"]`));
/** The airports that have a runway in the foot: a PC shows both, a phone the departure. */
const below = () => all('.wl-app-shell__foot [data-v="foot.rwy"]').length;
/** The core's answer to "Go on without": nothing of the booking is told any more. */
const answered = (s: Snapshot): Snapshot => { const now = structuredClone(s); delete now.flight!.bookingStanding; return now; };

test('risk 5: On board, Fuel, Cargo and Runway are away exactly while it is asked, and back after an answer, a restart and a look that tells nothing', async () => {
  for (const phone of [false, true]) for (const at of ['gone', 'changed'] as const) {
    media.phone = phone;
    const asks = standing(at), off = [answered(asks), standing('notKnown', { why: 'noAnswer' }), standing('stands'), standing('reading'), { ...asks, flight: { ...asks.flight!, bookingStanding: { ...asks.flight!.bookingStanding!, asks: false } } }];
    const { page, end } = await openLine(asks);
    assert.deepEqual(figures(), []);
    assert.equal(below(), phone ? 0 : 1, 'the runway of the departure does not come down into the foot');
    for (const now of off) {
      page.update(now);
      await tick();
      assert.deepEqual(figures(), FIGURES, `${at} ${now.flight!.bookingStanding?.at}`);
      assert.doesNotMatch(said(), /no longer has your booking|Your booking in|different booking/);
      page.update(asks);
      await tick();
      assert.deepEqual(figures(), [], 'asked again');
    }
    end();
    // A restart in the question: a page that begins with it, and one that begins after the answer.
    for (const [s, shown] of [[asks, []], [answered(asks), FIGURES]] as const) { const { end } = await openLine(s); assert.deepEqual(figures(), shown); end(); }
  }
});

test('risk a: each press goes out once with the booking that is shown, and what is refused goes with its question', async () => {
  for (const [s, press, path, body] of [
    [standing('gone'), 'dis.bookAgain', 'again', null], [standing('gone'), 'dis.withoutBooking', 'without', null], [standing('changed'), 'dis.withoutBooking', 'without', null],
    [standing('changed'), 'dis.flyBooking', 'fly', { from: 'XEXA', to: 'XEXD' }], [standing('changed', { from: null, to: null, sameAirports: true }), 'dis.flyBooking', 'fly', { from: null, to: null }],
  ] as const) {
    const { page, sent, end } = await openLine(s);
    for (let i = 0; i < 2; i++) { page.click(there(press)); await tick(); }
    assert.deepEqual(sent.map((x) => [x.url, x.body]), [[`/api/flights/${s.flight!.id}/booking/${path}`, body]], press);
    await sent[0].answer({ error: { message: 'What this answer does has changed.', code: 'question-changed' } }, 409);
    assert.match(said(), /What this answer does has changed\./);
    page.update(answered(s));
    await tick();
    assert.doesNotMatch(said(), /What this answer does has changed\./);
    end();
  }
});

test('risk a: a pointer that was on its way to one question presses nothing of the next', async () => {
  const { page, sent, end } = await openLine(standing('gone')), click = () => there('dis.withoutBooking').dispatchEvent(new window.MouseEvent('click', { bubbles: true, cancelable: true, detail: 1 }));
  const real = Date.now;
  try {
    let now = real() + 10 * GUARD_MS;
    Date.now = () => now;
    for (const next of [standing('changed'), standing('changed', { to: 'XEXC' })]) {
      page.update(next);
      click();
      await tick();
      assert.equal(sent.length, 0);
      now += 10 * GUARD_MS;
    }
    click();
    await tick();
    assert.equal(sent.length, 1, 'once it was there to be read it is taken');
  } finally { Date.now = real; }
  end();
});

test('risk b: where wayPoint does not book, "Book again" is neither offered nor spoken of, and the link is the way on', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const { end } = await openLine(standing('gone', { presses: ['goOn'] }));
    assert.deepEqual(presses(), ['dis.withoutBooking']);
    assert.match(said(), /vAMSYS no longer has your booking\.\s*Without a booking, no report will be sent\./);
    assert.doesNotMatch(said(), /[Bb]ook again|books once/);
    end();
  }
});

test('risk c: one button is filled while it asks, whatever else is asked, and the press that looks is there and not to be pressed', async () => {
  const beside: ((s: Snapshot) => void)[] = [() => {}, (s) => { s.flight!.offSince = s.now; }, (s) => { Object.assign(s.flight!.asks!.find((a) => a.state === 'current')!, { id: 'connect', canRetry: true, title: 'Connect' }); }];
  const cases: [BookingStanding['at'], string, Partial<BookingStanding>][] = [['gone', 'dis.bookAgain', {}], ['changed', 'dis.flyBooking', {}], ['changed', 'dis.flyBooking', { looks: true, presses: ['goOn'] }]];
  for (const phone of [false, true]) for (const [at, press, more] of cases) for (const also of beside) {
    media.phone = phone;
    const s = standing(at, more);
    also(s);
    const { end } = await openLine(s);
    assert.deepEqual(filled(), [press], `${at} ${phone}`);
    assert.deepEqual([there(press).disabled, there(press).getAttribute('aria-busy')], more.looks ? [true, 'true'] : [false, null]);
    assert.ok(!there('dis.withoutBooking').disabled && !there('dis.skip'));
    end();
  }
});

test('on a phone no button of the two questions breaks: a link too long to stand beside it stands under it', async () => {
  media.phone = true;
  for (const at of ['gone', 'changed'] as const) { const { end } = await openLine(standing(at)); assert.equal(all('[data-pair]').length, 0, at); end(); }
});

test('a countdown to connecting stays beside it and can be stopped', async () => {
  const s = standing('gone');
  Object.assign(s.flight!.asks!.find((a) => a.state === 'current')!, { id: 'connect', title: 'Connecting', countdown: { round: 2, secondsLeft: 9 } });
  const { end } = await openLine(s);
  assert.ok(there('dis.stop') && !there('dis.stop').disabled);
  assert.deepEqual(filled(), ['dis.bookAgain']);
  end();
});

test('the sentences of a booking that is another one, and why a look told nothing', async () => {
  const says = async (s: Snapshot) => { const { end } = await openLine(s), text = said(); end(); return text; }, PLAN = 'Your plan is for XMP123, XEXA to XEXB.';
  const other = await says(standing('changed')), same = await says(standing('changed', { from: null, to: null, sameAirports: true }));
  assert.ok(other.includes('Your booking in vAMSYS is now XEXA to XEXD.') && other.includes(`${PLAN} Fly this booking takes its plan and files it.`) && other.includes('Go on without Pegasus'));
  assert.match(same, /vAMSYS now has a different booking for XEXA to XEXB\.\s*Your plan is for XMP123\. Fly this booking/);
  assert.ok((await says(standing('changed', { why: 'noAnswer' }))).includes(`vAMSYS didn't answer. ${PLAN}`));
  assert.ok((await says(standing('changed', { why: 'siteDown' }))).includes(`vAMSYS has a fault. ${PLAN}`));
  assert.ok((await says(standing('changed', { why: 'limited' }))).includes(`vAMSYS was not read again. ${PLAN}`));
  assert.ok((await says(standing('gone'))).includes('Book again: wayPoint looks once more, then books once. Without a booking, no report will be sent.'));
});

test('airports that were not read are not named, and the link is the way on', async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const { end } = await openLine(standing('changed', { from: null, to: null, presses: ['goOn'] }));
    assert.match(said(), /vAMSYS now has a different booking\.\s*Your plan is for XMP123, XEXA to XEXB\./);
    assert.doesNotMatch(said(), /Fly this booking/);
    assert.deepEqual(presses(), ['dis.withoutBooking']);
    end();
  }
});

test('that it is filed stands there only where wayPoint files', async () => {
  const unfiled: [string, (s: Snapshot) => void][] = [
    ['filing is off', (s) => { s.setup.fileForMe = false; }], ['the plugin of the network is off', (s) => { s.plugins!.find((p) => p.id === 'vatsim')!.on = false; }], ['the flight is offline', (s) => { s.flight!.start!.scenario = 'vamsysOffline'; }],
  ];
  const promised: string[] = [];
  for (const [what, change] of unfiled) {
    const s = standing('changed');
    change(s);
    const { end } = await openLine(s);
    if (!/Fly this booking takes its plan\.(?! and)/.test(said())) promised.push(what);
    end();
  }
  assert.deepEqual(promised, []);
});

test('without the core nothing of it can be pressed', async () => {
  for (const at of ['gone', 'changed'] as const) {
    const s = standing(at), { page, sent, end } = await openLine(s), its = [at === 'gone' ? 'dis.bookAgain' : 'dis.flyBooking', 'dis.withoutBooking'];
    page.update(s, true);
    await tick();
    for (const press of its) { assert.equal(there(press).disabled, true, press); page.click(there(press)); }
    await tick();
    assert.equal(sent.length, 0);
    end();
  }
});
