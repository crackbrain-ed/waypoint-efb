import assert from 'node:assert/strict';
import { after, mock, test } from 'node:test';
import { flightBand, offBlockTone } from './flightBand.ts';
import { flightScreen, screenStage, simAsk } from './flightScreen.ts';
import type { Snapshot } from './state.ts';
import { close, render } from './testing/dom.ts';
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
