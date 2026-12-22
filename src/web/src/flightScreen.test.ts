import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, mock, test } from 'node:test';
import { flightBand, offBlockTone } from './flightBand.ts';
import { flightScreen, screenStage, simAsk } from './flightScreen.ts';
import { openLeg } from './openLeg.ts';
import type { Snapshot } from './state.ts';
import { act, close, createElement, createRoot, document, render, source, window, type Page } from './testing/dom.ts';
import { load, names, planNames, vatsimNames } from './testing/snapshots.ts';

after(close);

test('the stage drawn: the question first, then the completed flight, a started flight that waits, and what the core says', () => {
  assert.deepEqual((['resume-waiting', 'on-stand', 'on-stand-sim-closed', 'started-sim-off', 'taxi-out', 'ambiguous'] as const).map((n) => screenStage(load(n))),
    ['resume', 'onStand', 'onStand', 'prepare', 'taxiOut', 'unknown']);
});

test('a started flight waiting in Prepare asks for the sim only while it is off', () => {
  const s = load('started-sim-off');
  assert.deepEqual(simAsk(s), { flightId: 'example', title: 'Start MSFS 2024' });
  s.sim.lastName = 'Example sim';
  assert.equal(simAsk(s)!.title, 'Start Example sim');
  assert.equal(simAsk(load('connected-no-sample')), null);
  assert.equal(simAsk(load('interrupted-sim-closed')), null);
});

test('saved is said only of a completed flight that is in the file', () => {
  const s = load('on-stand');
  assert.equal(flightScreen(s).saved, true);
  s.sim.state = 'noData';
  assert.equal(flightScreen(s).saved, true);
  s.recorder.lastSavedAt = s.flight!.startedAt;
  assert.equal(flightScreen(s).saved, false);
  const failed = load('on-stand');
  failed.recorder.state = 'failed';
  assert.equal(flightScreen(failed).saved, false);
  assert.equal(flightScreen(load('cruise')).saved, false);
});

// Off blocks in a gentle colour (1.0.12 V4). Tones: calm more than 15 min before, near from 15, now from 5, late from 1 after.
/** The flight at the stand with the plan's off blocks `before` ms away (negative: past), on the snapshot's clock. */
function atStand(before: number): Snapshot {
  const s = load('plan-ready');
  s.now = new Date(Date.parse(s.flight!.plan!.times!.offBlocks!) - before).toISOString();
  return s;
}
const MIN = 60000;

test('off blocks takes a tone by the minutes left, and the words say the same (risk 1)', () => {
  const cases: [number, string, string][] = [
    [40 * MIN, 'calm', 'in 40 min'], [15 * MIN + 1000, 'calm', 'in 15 min'], [15 * MIN, 'near', 'in 15 min'], [12 * MIN, 'near', 'in 12 min'],
    [5 * MIN + 1000, 'near', 'in 5 min'], [5 * MIN, 'now', 'in 5 min'], [3 * MIN, 'now', 'in 3 min'], [0, 'now', 'in under 1 min'],
    [-59000, 'now', 'in under 1 min'], [-MIN, 'late', '1 min late'], [-3 * MIN, 'late', '3 min late'],
  ];
  for (const [before, tone, words] of cases) {
    const next = flightBand(atStand(before), false).next!;
    assert.deepEqual([next.id, next.tone, next.when, next.note], ['off', tone, words, 'plan'], `${before / MIN} min`);
    // The words carry the tone without the colour: "late" only when late, "in" otherwise.
    assert.equal(/ late$/.test(next.when!), tone === 'late', words);
  }
  assert.deepEqual([offBlockTone(16 * MIN), offBlockTone(15 * MIN), offBlockTone(5 * MIN), offBlockTone(-MIN + 1), offBlockTone(-MIN)], ['calm', 'near', 'now', 'now', 'late']);
});

test('the page colours the countdown and the minute ticks by the tone, and keeps the plan tag', () => {
  for (const [before, tone] of [[20 * MIN, 'calm'], [12 * MIN, 'near'], [3 * MIN, 'now'], [-3 * MIN, 'late']] as const) {
    const page = render(atStand(before));
    const next = page.find('.ol-next');
    assert.equal(next.dataset.tone, tone);
    assert.match(page.text('.ol-next__time'), /\d\d:\d\dZ plan/);
    const ticks = page.app.querySelector<HTMLElement>('.ol-open__ticks');
    // Ticks stand only while a minute or more is left; where they do they share the tone.
    assert.equal(ticks?.dataset.tone, before >= MIN ? tone : undefined);
    // Nothing blinks or calls for it: no soon glow before the last minute, no alert, no live region of its own.
    assert.equal(next.hasAttribute('data-soon'), false);
    assert.equal(next.querySelector('[role="alert"], [aria-live]') === null, true);
    page.unmount();
  }
});

test('the tone comes from the snapshot\'s clock, not the browser\'s, also an hour off (risk 2)', () => {
  const s = atStand(12 * MIN);
  for (const skew of [-3600000, 3600000]) {
    mock.timers.enable({ apis: ['Date'], now: Date.parse(s.now) + skew });
    try {
      assert.deepEqual([flightBand(s, false).next!.tone, flightBand(s, false).next!.when], ['near', 'in 12 min']);
      const page = render(s);
      assert.deepEqual([page.find('.ol-next').dataset.tone, page.text('.ol-next__when')], ['near', 'in 12 min']);
      page.unmount();
    } finally {
      mock.timers.reset();
    }
  }
});

test('an old page has no tone: lost, or a flight waiting to resume (risk 3)', () => {
  const late = atStand(-10 * MIN);
  const lost = flightBand(late, true).next!;
  assert.deepEqual([lost.tone, lost.when, lost.at !== null, lost.late], [null, null, true, false]);
  const page = render(late, { lost: true });
  assert.equal(page.find('.ol-next').hasAttribute('data-tone'), false);
  assert.equal(page.app.querySelector('.ol-open [data-tone]') === null, true);
  page.unmount();
  const resumed = atStand(-10 * MIN);
  resumed.flight!.interruption = { ...load('resume-waiting').flight!.interruption!, stageBefore: 'prepare', resumeWaiting: true };
  const band = flightBand(resumed, false);
  assert.deepEqual([band.stage, band.next?.id, band.next?.tone, band.next?.when], ['resume', 'off', null, null]);
});

test('off blocks without a time is a plain dash with its words and no colour, and the other gates keep their look', () => {
  const s = atStand(12 * MIN);
  s.flight!.plan!.times!.offBlocks = null;
  const next = flightBand(s, false).next!;
  assert.deepEqual([next.id, next.at, next.when, next.tone, next.note], ['off', null, null, null, 'No off-block time on the plan']);
  const page = render(s);
  const dash = page.find('.ol-next__when');
  assert.deepEqual([dash.textContent, dash.getAttribute('aria-hidden'), dash.hasAttribute('data-none')], ['-', 'true', true]);
  assert.equal(page.text('.ol-next__time'), 'No off-block time on the plan');
  assert.equal(page.app.querySelector('.ol-open [data-tone]') === null, true);
  page.unmount();
  // Without a plan at all it says the same.
  assert.equal(flightBand(load('prepare'), false).next!.note, 'No off-block time on the plan');
  // V4.5: no other gate takes a tone, in any moment of the flight.
  for (const name of [...names, ...vatsimNames, ...planNames]) {
    const band = flightBand(load(name), false);
    if (band.next && band.next.id !== 'off') assert.equal(band.next.tone, null, name);
  }
});

// The loading in flipping numbers (1.0.12 V9).
/** The example flight while it loads, with these amounts in place of the recorded ones. */
function loadingWith(amounts: Record<string, unknown> = {}): Snapshot {
  const s = load('plan-loading');
  Object.assign(s.flight!.loading!, { fuelNowKg: 4850, fuelPlanKg: 7400, cargoPercent: 35, boarded: 64, paxPlanned: 162, ...amounts });
  return s;
}
const lines = (page: Page) => page.all('.ol-sv');
const flips = (page: Page) => page.all('.ol-flip__now').map((e) => `${e.previousElementSibling!.textContent}>${e.textContent}`);
const label = (page: Page) => page.find('.ol-instr__svg').getAttribute('aria-label')!;

test('V9.1, V9.5, V9.6: fuel, cargo, passengers in this order, how much of how much, and one sentence each', () => {
  const page = render(loadingWith());
  assert.deepEqual(lines(page).map((l) => l.querySelector('text')!.textContent), ['Fuel', 'Cargo', 'Passengers']);
  assert.deepEqual(lines(page).map((l) => [...l.querySelector('.ol-count')!.children].map((e) => e.textContent)),
    [['4,850', 'of 7,400 kg', 'plan'], ['35', '%'], ['64', 'of 162', 'plan']]);
  assert.equal(label(page), 'The aircraft at its stand. Fuel: 4,850 of the 7,400 kg on the plan. Cargo: 35 %. Passengers: 64 of the 162 on the plan.');
  assert.equal(page.find('.ol-instr__svg').getAttribute('role'), 'img', 'the digits themselves are not read out');
  assert.equal(page.find('.ol-instr__svg').closest('[aria-live], [role="status"]'), null);
  page.unmount();
});

test('V9.2: only a digit that changed flips, and a place the number grows by', () => {
  const page = render(loadingWith());
  assert.deepEqual(flips(page), [], 'nothing flips as the page opens');
  page.update(loadingWith({ fuelNowKg: 4860 }));
  assert.deepEqual(flips(page), ['5>6']);
  page.update(loadingWith({ fuelNowKg: 4860, boarded: 100 }));
  assert.deepEqual(flips(page).slice(-3), ['>1', '6>0', '4>0']);
  page.unmount();
  // A place lost and gained again flips in again, also one the page opened with.
  const back = render(loadingWith({ fuelNowKg: null, boarded: 100 }));
  back.update(loadingWith({ fuelNowKg: null, boarded: 99 }));
  assert.deepEqual(flips(back), ['0>9', '0>9']);
  back.update(loadingWith({ fuelNowKg: null, boarded: 100 }));
  assert.deepEqual(flips(back), ['>1', '9>0', '9>0']);
  back.unmount();
});

test('V9.3, V9.4: no number is the word and a moving bar; done is the full bar and the check; not known moves nothing', () => {
  const page = render(loadingWith({ fuelNowKg: null, cargoPercent: null, boarded: null }));
  assert.deepEqual(lines(page).map((l) => [...l.querySelectorAll('text')].at(-1)!.textContent), ['Refuelling', 'Loading', 'Boarding']);
  assert.equal(page.all('.ol-a-run').length, 3);
  assert.equal(page.all('.ol-count').length, 0);
  const done = { state: 'done', words: 'done in GSX' };
  page.update(loadingWith({ refuel: done, boarding: done, cargoPercent: null }));
  assert.deepEqual(lines(page).map((l) => [!!l.querySelector('.ol-g-done'), !!l.querySelector('[href="#i-check"]'), l.textContent]),
    [[true, true, 'Fuel'], [false, false, 'CargoNot known'], [true, true, 'Passengers']]);
  assert.equal(page.all('.ol-a-run, .ol-flip').length, 0);
  page.unmount();
});

test('V9 risk 1: a text in place of a number is never drawn: the plain bar and its word', () => {
  const evil = '<img src=x onerror=alert(1)>';
  for (const bad of [evil, '4850', NaN, Infinity, -5, {}, [64], true]) {
    const page = render(loadingWith({ fuelNowKg: bad, cargoPercent: bad, boarded: bad }));
    assert.equal(page.all('.ol-count, .ol-sv img').length, 0, String(bad));
    assert.equal(page.all('.ol-a-run').length, 3, String(bad));
    assert.doesNotMatch(page.app.innerHTML, /onerror/);
    page.unmount();
  }
  const plan = render(loadingWith({ fuelPlanKg: evil, paxPlanned: evil }));
  assert.deepEqual([plan.all('.ol-sv img').length, plan.all('.ol-count')[0].textContent], [0, '4,850kg']);
  assert.doesNotMatch(label(plan), /img/);
  plan.unmount();
  for (const file of ['FlipNumber', 'LegInstrument']) assert.doesNotMatch(readFileSync(new URL(`components/${file}.tsx`, import.meta.url), 'utf8'), /innerHTML/i);
});

test('V9 risk 2: the number keeps no time of its own, and an unchanged one is left as it is', async () => {
  const { FlipNumber } = await source('/src/components/FlipNumber.tsx');
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const calls: string[] = [];
  const undo = [globalThis, window].flatMap((on) => (['setTimeout', 'setInterval', 'requestAnimationFrame'] as const).filter((name) => name in on).map((name) => {
    const real = (on as any)[name];
    (on as any)[name] = (...args: unknown[]) => { calls.push(name); return real.apply(on, args); };
    return () => { (on as any)[name] = real; };
  }));
  const show = (text: string) => act(() => root.render(createElement(FlipNumber, { text, still: false })));
  try {
    show('4,850');
    show('4,860');
    const [html, nodes] = [host.innerHTML, [...host.querySelectorAll('*')]];
    for (let i = 0; i < 5; i++) show('4,860');
    assert.equal(host.innerHTML, html);
    assert.ok([...host.querySelectorAll('*')].every((n, i) => n === nodes[i]), 'the same digits: no movement starts again');
    assert.deepEqual(calls, []);
  } finally { for (const back of undo) back(); }
  act(() => root.unmount());
  host.remove();
});

test('V9 risk 3: a paused, stopped or lost flight shows its last numbers faint and still, and says so', () => {
  const old: [string, (s: Snapshot) => void, boolean][] = [
    ['paused', (s) => { s.sim.state = 'paused'; }, false],
    ['lost', () => {}, true],
    ['resumed', (s) => { s.flight!.interruption = load('interrupted-restart').flight!.interruption; s.flight!.interruption!.stageBefore = 'prepare'; }, false],
  ];
  for (const [name, make, lost] of old) {
    const page = render(loadingWith());
    page.update(loadingWith({ fuelNowKg: 4860 }));
    assert.equal(flips(page).length, 1);
    const s = loadingWith({ fuelNowKg: 5990, boarded: 101 });
    make(s);
    page.update(s, lost);
    assert.equal(openLeg(s, lost).instrument!.faint, true, name);
    assert.ok(page.find('.ol-instr').hasAttribute('data-faint'), name);
    assert.deepEqual(flips(page), [], name);
    assert.match(label(page), /The numbers are the last ones read\.$/, name);
    // Read again and unchanged: what stood still does not flip after the fact.
    page.update(loadingWith({ fuelNowKg: 5990, boarded: 101 }));
    assert.deepEqual(flips(page), [], name);
    page.unmount();
  }
});

test('V9 risk 3: old and without a count, the track is empty: no bar moves and none reads as full', () => {
  const none = { fuelNowKg: null, cargoPercent: null, boarded: null };
  const page = render(loadingWith(none));
  assert.equal(page.all('.ol-a-run').length, 3);
  const s = loadingWith(none);
  s.sim.state = 'paused';
  for (const [snapshot, lost] of [[s, false], [loadingWith(none), true]] as const) {
    page.update(snapshot, lost);
    assert.deepEqual([page.all('.ol-sv .ol-g-tape').length, page.all('.ol-sv .ol-g-fill').length], [3, 0]);
  }
  page.unmount();
});

test('V9 risk 4: the part from the plan carries its tag in the words and in the sentence; a reading never does', () => {
  const page = render(loadingWith());
  for (const [i, planned] of [[0, '7,400'], [2, '162']] as const) {
    const count = lines(page)[i].querySelector('.ol-count')!;
    const of = [...count.children].find((e) => e.textContent!.includes(planned))!;
    assert.ok(of.nextElementSibling?.matches('.wp-vital__flag'));
    assert.equal(of.nextElementSibling!.textContent, 'plan');
    assert.match(label(page), new RegExp(`of the ${planned}[^.]* on the plan\\.`));
  }
  assert.equal(lines(page)[1].querySelector('.wp-vital__flag'), null);
  // The plan alone is never drawn as an amount.
  page.update(loadingWith({ fuelNowKg: null, boarded: null }));
  assert.doesNotMatch(lines(page).map((l) => l.textContent).join() + label(page), /7,400|162/);
  page.unmount();
});
