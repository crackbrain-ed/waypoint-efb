// The pilot books in their own browser and comes back: the next step is the button, one return is told once, and what the look said stands first.
import assert from 'node:assert/strict';
import { act } from 'react';
import { after, test } from 'node:test';
import { dispatchViews, byHand, looksBack } from '../../testing/dispatchViews.ts';
import { close, document, window } from '../../testing/dom.ts';
import { openLine, tick } from '../../testing/aroundViews.ts';

after(close);
let front = true;
Object.defineProperty(document, 'hasFocus', { value: () => front, configurable: true });
const all = (selector: string) => [...document.querySelectorAll<HTMLButtonElement>(selector)];
const filled = () => all('.wl-app-shell__stage .wl-button').filter((b) => !/wl-button--(quiet|link)/.test(b.className)).map((b) => b.textContent);
const links = () => all('.wl-step-note__outs button').map((b) => b.textContent);
/** What the pilot sees: without the copy of the sentence that is only spoken. */
const said = () => { const seen = document.querySelector('.wl-app-shell__stage')!.cloneNode(true) as HTMLElement; seen.querySelectorAll('.wl-said').forEach((x) => x.remove()); return seen.textContent!; };
const turn = (type: 'blur' | 'focus') => act(() => { window.dispatchEvent(new window.Event(type)); });

test('the airline is the button while the pilot books, and while it looks nothing offers to open or to read', async () => {
  for (const [s, wantFilled, wantLinks, words] of [
    [byHand(), ['Open vAMSYS'], ["I've booked it", 'Values to copy', 'Skip booking', 'Stop Dispatch'], 'Book your flight in vAMSYS. Set network VATSIM and SimBrief on, then press Create Booking. When you come back, wayPoint looks for your booking.'],
    [looksBack(), [], ['Skip booking', 'Stop Dispatch'], 'Looking for your booking.'],
    [dispatchViews.planLate()[0], ['Read plan again'], ['Open vAMSYS', 'Skip the plan', 'Stop Dispatch'], "Your booking's plan isn't in SimBrief yet. Generate it on the booking's page in vAMSYS, then press Read plan again."],
  ] as const) {
    const { end } = await openLine(s);
    assert.deepEqual([filled(), links()], [wantFilled, wantLinks], words);
    assert.ok(said().includes(words), said());
    assert.doesNotMatch(said(), /Nothing is read until|wayPoint books XEXA|Check again/);
    end();
  }
});

test('what the look said stands before how to book, and only a list that was read says that there is none', async () => {
  for (const [why, first] of [['ready', 'vAMSYS shows no booking for this flight yet.'], ['none', 'vAMSYS is at another airline.'], ['signedOut', "You're signed out of vAMSYS."], ['robotCheck', 'vAMSYS asks whether you are a person.'], ['noAnswer', "vAMSYS didn't answer."], ['limited', 'vAMSYS was not read again.'], ['siteDown', 'vAMSYS has a fault.']] as const) {
    const { end } = await openLine(byHand(why));
    assert.ok(said().includes(`${first} Set network VATSIM`), said());
    assert.equal(/shows no booking/.test(said()), why === 'ready');
    assert.ok(links().includes("I've booked it"));
    end();
  }
});

test('a booking that may be from before the flight is no "no booking", and "I\'ve booked it" stays', async () => {
  const { end } = await openLine(byHand(null, true));
  assert.ok(said().includes("wayPoint doesn't know if your flight is booked. Set network VATSIM"), said());
  assert.doesNotMatch(said(), /shows no booking/);
  assert.ok(links().includes("I've booked it"));
  end();
});

test('a read of the plan that failed says why once, and the button is the one its words name', async () => {
  const s = dispatchViews.planLate()[0], ask = s.flight!.asks!.find((a) => a.id === 'makePlan')!;
  ask.line = "No answer from SimBrief. Press Read plan again.";
  s.flight!.planRead = { ...s.flight!.planRead!, state: 'failed', message: 'No answer from SimBrief.' };
  const { end } = await openLine(s);
  assert.equal(said().split('No answer from SimBrief.').length, 2, said());
  assert.deepEqual(filled(), ['Read plan again']);
  assert.doesNotMatch(said(), /isn't in SimBrief yet|I've booked it/);
  end();
});

test('risk 4: one return is told once, and only where the page had lost the front', async () => {
  const { sent, page, end } = await openLine(byHand()), told = () => sent.filter((x) => x.url.endsWith('/booking/back')).length;
  turn('focus');
  assert.equal(told(), 0, 'it never left');
  for (const n of [1, 2]) {
    turn('blur');
    turn('focus');
    turn('focus');
    await tick();
    assert.equal(told(), n);
    await sent.at(-1)!.answer(byHand());
    turn('focus');
    await tick();
    assert.equal(told(), n, 'the front without leaving it is no return');
  }
  // Without the step nothing is told.
  page.update(dispatchViews.planLate()[0]);
  await tick();
  turn('blur');
  turn('focus');
  assert.equal(told(), 2);
  end();
  // The airline's page had the front before the step was drawn.
  front = false;
  const late = await openLine(byHand());
  turn('focus');
  assert.equal(late.sent.filter((x) => x.url.endsWith('/booking/back')).length, 1);
  late.end();
  front = true;
});

test('a phone that comes to the front is no return', async () => {
  const { sent, end } = await openLine(byHand(), { lock: { here: 'device' } });
  turn('blur');
  turn('focus');
  assert.deepEqual(sent, []);
  end();
});
