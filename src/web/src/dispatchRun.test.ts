// Fly while Dispatch runs: the ticket with its steps.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { askQueue } from './asks.ts';
import { runRows, together, withoutPress } from './dispatchRun.ts';
import { CANT_TELL } from './flyModel.ts';
import type { PlanAsk, Snapshot } from './state.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';

after(close);

const tick = () => act(async () => {});
const held = load('starting-held-booking').flight!.starting!;
/** A fixture with the run still held, so Dispatch is at work in it. */
const during = (name: string, heldFor: 'booking' | 'plan' | 'filing' = 'booking'): Snapshot => {
  const s = load(name);
  s.flight!.starting = { ...structuredClone(held), heldFor };
  return s;
};
const asking = (s: Snapshot, id: string, ask: Partial<PlanAsk>): Snapshot => {
  Object.assign(s.flight!.asks!.find((a) => a.id === id)!, ask);
  return s;
};
const rows = (page: Page) => page.all('.fx-step').map((li) => {
  const [, name, word] = li.querySelector('.fx-step__row')!.children;
  return [name.textContent, li.getAttribute('data-state'), word.textContent].join(' / ');
});
const openRow = (page: Page) => page.all('.fx-step[aria-current]').map((li) => li.getAttribute('data-row'));
const filled = (page: Page) => page.all('.wp-button--primary').map((b) => b.textContent);
const say = (page: Page) => page.text('.fx-step__say');
const apps = (page: Page) => page.all('.fx-apps__row').map((r) => `${r.querySelector('.fx-apps__state')?.textContent ?? ''}|${r.children[1].textContent}`);

test('the ticket is the page: no ask bar, no cards, no second line in the header, and one filled button at most', () => {
  for (const name of ['starting-held-booking', 'starting-held-filing', 'starting-held-skipped', 'starting-waits-sim', 'starting-sim-not-ready', 'starting-sim-closed',
    'starting-tools', 'starting-one-failed', 'starting-just-fly', 'dispatch-booking-ask'] as const) {
    const page = render(load(name));
    assert.equal(page.all('.fx-pass--run').length, 1, name);
    assert.equal(page.all('.wp-app__bar, .wp-ask, .fx-how, .wp-run, .wp-place__line').length, 0, name);
    assert.ok(filled(page).length <= 1, `${name}: ${filled(page)}`);
    assert.equal(openRow(page).length, 1, name);
    page.unmount();
  }
});

test('each step stands in its state, and the one the ask belongs to is open with its button', async () => {
  const page = render(load('starting-held-booking'));
  assert.deepEqual(openRow(page), ['book']);
  assert.deepEqual(filled(page), ["I've booked it"]);
  assert.match(rows(page)[0], /\/ needs \/ Needs you$/);
  assert.ok(rows(page).slice(1, 5).every((r) => r.includes('/ waiting /')), String(rows(page)));
  page.click(page.button("I've booked it"));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'read' }]);
  page.unmount();
  const filing = render(load('starting-held-filing'));
  assert.deepEqual(rows(filing).slice(0, 2).map((r) => r.split(' / ')[1]), ['done', 'done']);
  assert.deepEqual(openRow(filing), ['file']);
  filing.unmount();
});

test('while wayPoint works there is no filled button, and going on without the step is the one press', () => {
  const page = render(during('vamsys-window-working'));
  assert.deepEqual(filled(page), []);
  assert.match(rows(page)[0], /\/ working \/ $/);
  assert.deepEqual(page.all('.fx-step__do button').map((b) => b.textContent), ['Skip booking']);
  page.unmount();
});

test('the values that differ stand side by side, with one press', () => {
  const s = asking(during('vamsys-submit', 'filing'), 'submitFiling', {
    window: 'stopped', open: 'Look at the form', line: 'wayPoint did not file: the form shows level F330, not F350. Press Look at the form to check it and file it there.',
    differs: { said: 'wayPoint did not file: the level differs.', then: 'Check it on the form and file it there.', here: { name: 'Your plan', value: 'F350' }, there: { name: 'The form', value: 'F330' } },
  });
  const page = render(s);
  assert.match(page.text('.fx-step[data-tone="differs"] .fx-step__row'), /Differs/);
  assert.deepEqual(page.all('.fx-compare > div').map((d) => d.textContent), ['Your planF350', 'The formF330']);
  assert.deepEqual(filled(page), ['Look at the form']);
  page.unmount();
});

test("at wayPoint's own limit the step waits with a clock, says when, and has no filled button", () => {
  const s = asking(during('vamsys-submit', 'filing'), 'submitFiling', {
    window: 'limited', until: '2026-01-10T10:20:00Z', line: 'wayPoint files by itself at 10:20Z. It has asked myVATSIM as often as it may for now.',
  });
  const page = render(s);
  assert.match(say(page), /files by itself at 10:20Z/);
  assert.ok(page.find('.fx-step[data-state="limited"]'));
  assert.deepEqual(filled(page), []);
  assert.match(page.text('.fx-ways'), /File it myself/);
  page.unmount();
});

test('where wayPoint does not go on after its limit, filing by hand is the filled button', () => {
  const page = render(asking(during('vamsys-submit', 'filing'), 'submitFiling', {
    window: 'stopped', open: 'File it myself', canRetry: true, line: 'wayPoint did not file. Try again at 10:54Z. Press File it myself to file it now, or Look at the form after that time.',
  }));
  assert.deepEqual(filled(page), ['File it myself']);
  assert.equal(say(page), 'wayPoint did not file. Try again at 10:54Z. File it now, or Look at the form after that time.');
  assert.match(page.text('#ask-ways'), /Look at the form.*Skip filing/);
  page.unmount();
});

test('everything else is behind Other ways, with going on without the step last, and Escape closes it', async () => {
  const page = render(during('vamsys-window-stopped'));
  const ways = page.button('Other ways');
  assert.equal(page.find('#ask-ways').hidden, true);
  page.click(ways);
  assert.equal(page.find('#ask-ways').hidden, false);
  const words = page.all('#ask-ways button').map((b) => b.textContent);
  assert.equal(words.at(-1), 'Skip booking');
  page.key('Escape');
  assert.equal(page.find('#ask-ways').hidden, true);
  page.click(ways);
  page.click(page.button('Skip booking'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'skip', ask: 'makePlan' }]);
  page.unmount();
});

test('the new plan is not there: it is said, the press stays, and the older plan is taken only by name', async () => {
  const page = render(asking(load('starting-held-booking'), 'makePlan', {
    title: "The new plan isn't there yet", line: "SimBrief's latest was made 08:12Z, before you pressed Dispatch. Press I've booked it again in a moment.", stalled: true,
    offers: { requestId: '900000004', from: 'XEXB', to: 'XEXC', madeAt: '2026-01-10T08:12:00Z' },
  }));
  assert.match(say(page), /^The new plan isn't there yet\. SimBrief's latest was made 08:12Z/);
  page.click(page.button("I've booked it"));
  await tick();
  page.click(page.button('Other ways'));
  page.click(page.button('Use this plan'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'read' }, { type: 'usePlan', requestId: '900000004' }]);
  page.unmount();
});

test('a step that was skipped holds the apps until one press says to start them anyway', async () => {
  const page = render(load('starting-held-skipped'));
  assert.deepEqual(openRow(page), ['start']);
  assert.equal(say(page), 'You skipped the plan. Your apps have not started.');
  assert.deepEqual(filled(page), ['Start the apps anyway']);
  assert.ok(rows(page).some((r) => r.includes('/ off / Skipped')));
  page.click(page.button('Start the apps anyway'));
  await tick();
  assert.deepEqual(page.planned, [{ type: 'startAnyway' }]);
  page.unmount();
});

test('the apps are inside Start, in order; one that only waits says nothing', async () => {
  let page = render(load('starting-waits-sim'));
  assert.equal(say(page), 'Waiting for MSFS, then REX Atmos Core.');
  assert.deepEqual(apps(page).slice(0, 5), ['Running|Active Sky', 'Running|Volanta', 'Loading, not ready yet|MSFS 2024', '|REX Atmos Core', '|BeyondATC']);
  assert.deepEqual(page.all('.fx-apps__cap').map((c) => c.textContent), ['After MSFS is ready']);
  page.unmount();
  for (const [name, line, word, sim] of [
    ['starting-sim-not-ready', 'MSFS was not ready after 15 minutes. REX Atmos Core has not started.', 'MSFS not ready', 'Not ready'],
    ['starting-sim-closed', 'MSFS closed. REX Atmos Core has not started.', 'MSFS closed', 'Not running'],
  ] as const) {
    page = render(load(name));
    assert.equal(say(page), line);
    assert.equal(page.text('.fx-step[data-tone="failed"] .fx-step__word'), word);
    assert.deepEqual(apps(page).slice(2, 4), [`${sim}|MSFS 2024`, 'Not started|REX Atmos Core']);
    assert.deepEqual(filled(page), ['Try again']);
    page.click(page.button('Try again'));
    await tick();
    assert.deepEqual(page.planned, [{ type: 'startRetry' }]);
    page.unmount();
  }
});

test('the start order can be looked into before its time, and has no press there', () => {
  const page = render(load('starting-held-filing'));
  assert.equal(page.all('.fx-apps').length, 0);
  page.click('.fx-step[data-row="start"] button');
  assert.match(page.text('.fx-step[data-row="start"] .fx-step__say'), /^Your apps start in this order once the flight is booked, planned and filed\.$/);
  assert.equal(page.all('.fx-step[data-row="start"] .fx-step__do').length, 0);
  assert.ok(apps(page).length > 1);
  page.click('.fx-step[data-row="start"] button');
  assert.equal(page.all('.fx-apps').length, 0);
  page.unmount();
});

test('asks beside the steps wait in one row, and come forward by a press', () => {
  const s = load('dispatch-booking-ask');
  const { later, rows: all } = runRows(s, askQueue(s, null), null);
  const page = render(s);
  assert.equal(page.all('.fx-step[data-row="later"]').length, later.length ? 1 : 0);
  if (later.length) {
    page.click('.fx-step[data-row="later"] button');
    assert.deepEqual(page.all('.fx-later__item > span:not(.wp-icon-tile)').map((b) => b.textContent), later.map((i) => i.title));
    page.click(`.fx-later__item[aria-label="Bring forward: ${later[0].title}"]`);
    assert.deepEqual(openRow(page), [later[0].id]);
  }
  assert.equal(all.filter((r) => r.open).length, 1);
  page.unmount();
});

test('a value that can not be read is never guessed on the ticket', () => {
  const s = load('starting-held-filing');
  s.flight!.plan = { ...s.flight!.plan!, paxCount: null, initialAltitudeFt: null };
  const page = render(s);
  const facts = Object.fromEntries(page.all('.fx-facts > div').map((d) => [d.querySelector('dt')!.textContent, d.querySelector('dd')!.textContent]));
  assert.equal(facts.Passengers, CANT_TELL);
  assert.equal(facts.Level, CANT_TELL);
  assert.match(page.text('.fx-source'), /^From your plan, read \d\d:\d\dZ\./);
  page.unmount();
});

test('Stop asks first, and the menu opens the record', () => {
  const page = render(load('starting-held-booking'));
  assert.match(page.text('.fx-foot'), /Your booking stays on vAMSYS/);
  page.click(page.button('More'));
  page.click(page.button('Flight record'));
  assert.ok(page.find('.wp-sheet[data-open], [role="dialog"][data-open]'));
  page.unmount();
  const again = render(load('starting-held-booking'));
  again.click(again.button('Stop'));
  assert.ok(again.find('.wp-dialog'));
  again.unmount();
});

test("the ask's line does not name the button that stands under it", () => {
  for (const [line, words, said] of [
    ['You are not signed in to VATSIM. Press Sign in to VATSIM: wayPoint goes on by itself after that.', 'Sign in to VATSIM', 'You are not signed in to VATSIM. wayPoint goes on by itself after that.'],
    ['The form differs. Press Look at the form to check it and file it there.', 'Look at the form', 'The form differs. Check it and file it there.'],
    ['It stopped. Press Choose the flight and open the one you want.', 'Choose the flight', 'It stopped. Open the one you want.'],
    ['It stopped. Press Look at the form to see it.', 'Look at the form', 'It stopped.'],
    ["Press I've booked it.", "I've booked it", ''],
    ['Press Book now to go on, or I\'ve booked it if it is made.', 'Book now', 'Press Book now to go on, or I\'ve booked it if it is made.'],
    ['Nothing to press.', 'Anything', 'Nothing to press.'],
    ['A line.', null, 'A line.'],
  ] as const) assert.equal(withoutPress(line, words), said);
});

test('a phone has one row for what is through', () => {
  const s = load('starting-held-filing');
  const { rows: all } = runRows(s, askQueue(s, null), null);
  assert.deepEqual(together(all).map((r) => r.title).slice(0, 2), ['Booked and planned', all[2].title]);
  const first = load('starting-held-booking');
  const before = runRows(first, askQueue(first, null), null).rows;
  assert.equal(together(before), before);
});
