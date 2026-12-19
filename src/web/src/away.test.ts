import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { awayBar } from './away.ts';
import { CoreError } from './answer.ts';
import { act, close, render } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';
import type { AwayView, Snapshot } from './state.ts';

after(close);

const steps = ['askLeave', 'leaving', 'leaveByHand', 'away', 'checking', 'taken', 'connectedAs', 'coordinate', 'observer', 'cantTellAtc', 'connecting', 'connectByHand',
  'lookingForPlan', 'planUnread', 'planWaits', 'planChanged', 'planGone', 'planByHand', 'filing', 'filingUnknown', 'back'] as const;
const here = { callsign: 'LOVV_CTR', frequency: '134.350' };

function away(step: AwayView['step'], more: Partial<AwayView> = {}, change: Partial<NonNullable<Snapshot['flight']>> = {}): Snapshot {
  const s = load('vatsim-cruise');
  return { ...s, flight: { ...s.flight!, asks: [], atc: undefined, ...change, away: {
    step, since: '2026-01-10T20:31:20+00:00', offline: step === 'away', callsign: 'WPT101', type: 'A320', here: null, online: null, observer: null, squawk: null,
    mine: null, theirs: null, line: null, button: null, fileByHand: false, notSaved: false, byHand: false, ...more,
  } } };
}
const line = (...args: Parameters<typeof away>) => awayBar(away(...args))!.line;

test('every step has its words, and no dash in them', () => {
  for (const step of steps) {
    const bar = awayBar(away(step, { here, observer: 'WPT101_OBS', mine: 'XAAAB', theirs: 'XAAAC' }))!;
    assert.ok(bar.title, step);
    assert.doesNotMatch(JSON.stringify(bar), /[\u2012-\u2015]|undefined|null/, step);
  }
  assert.equal(awayBar(load('vatsim-cruise')), null);
});

test('no step needs a controller or a callsign to be drawn', () => {
  for (const step of steps) {
    const page = render(away(step));
    assert.ok(page.all('.wp-ask, .wp-action-bar').length > 0, step);
    assert.doesNotMatch(page.text(), /undefined/, step);
    page.unmount();
  }
  assert.equal(awayBar(away('coordinate'))!.title, 'A controller is online here');
  assert.match(line('observer'), /^When the controller agrees/);
});

test('every wait after the connect has a way on, and the form opens again for who files it themselves', () => {
  const words = (step: AwayView['step'], more: Partial<AwayView> = {}) => {
    const bar = awayBar(away(step, { mine: 'XAAAB', theirs: 'XAAAC', ...more }))!;
    return [bar.main?.words, ...(bar.others ?? []).map((o) => o.words)];
  };
  const byHand = { byHand: true };
  assert.deepEqual(words('lookingForPlan'), [undefined]);
  assert.deepEqual(words('lookingForPlan', byHand), ['File it myself', 'Carry on without it']);
  assert.deepEqual(words('planUnread'), [undefined, 'Carry on without it']);
  assert.deepEqual(words('planUnread', byHand), ['File it myself', 'Carry on without it']);
  assert.deepEqual(words('planWaits'), [undefined, 'Carry on without it']);
  assert.deepEqual(words('planByHand'), ['File it myself', 'Carry on without it']);
  assert.deepEqual(words('planGone'), ["File SimBrief's plan", 'File it myself', 'Carry on without it']);
  assert.deepEqual(words('planChanged', byHand), ['Keep this plan', 'File it myself']);
  assert.deepEqual(words('filing', { button: 'Look at the form' }), ['Look at the form', 'Carry on without it']);
  assert.deepEqual(words('filing'), [undefined]);
  assert.deepEqual(words('filingUnknown'), ['Look at myVATSIM', 'Carry on without it']);
  for (const step of ['connecting', 'connectByHand'] as const) assert.deepEqual(words(step), [undefined, 'Stay away']);
});

test('what stops the return promises nothing that does not happen', () => {
  assert.equal(line('taken'), "Press I'm back again when it is free.");
  const other = awayBar(away('connectedAs', { observer: 'WPT205' }))!;
  assert.deepEqual([other.title, other.line, other.main!.words], ['vPilot is connected as WPT205', 'Connect now ends that and connects WPT101.', 'Connect now']);
});

test('away says top of descent and the next ATC, each as far as it can be told', () => {
  const next = { callsign: 'LOVV_CTR', name: 'Wien', frequency: '134.350', distanceNm: 180.4, minutes: 25.2, atArrival: false };
  const atc = { state: 'ok' as const, why: null, hereKnown: true, here: [], next: [next], nearUnplaced: [] };
  assert.match(line('away', {}, { atc }), /^Top of descent in \d+ min · Next ATC LOVV_CTR, likely in 25 min$/);
  assert.match(line('away', {}, { atc: { ...atc, next: [{ ...next, minutes: null }] } }), /likely in 180 nm$/);
  assert.match(line('away', {}, { atc: { ...atc, state: 'none', next: [] } }), /No ATC seen online ahead$/);
  assert.equal(line('away', {}, { place: null }), "Top of descent: can't tell · Next ATC: can't tell");
  assert.match(line('away', { here }), /^LOVV_CTR is online where you are · /);
  const down = away('away');
  assert.match(awayBar({ ...down, stage: { ...down.stage, id: 'descent' } })!.line, /^Your aircraft has started down/);
});

test('an airline flight is told its airline may not count the time: at the question and in the first minute', () => {
  const start = { ...load('vatsim-cruise').flight!.start!, scenario: 'vamsysVatsim' };
  assert.match(line('askLeave', { here }, { start }), /permission first\. Your airline may not count time off VATSIM\.$/);
  const soon = away('away', {}, { start });
  assert.match(awayBar({ ...soon, now: '2026-01-10T20:31:50+00:00' })!.line, /Your airline may not/);
  assert.doesNotMatch(awayBar({ ...soon, now: '2026-01-10T20:32:30+00:00' })!.line, /Your airline/);
  assert.doesNotMatch(line('askLeave', { here }), /airline/);
});

test('back names the squawk and who is online, or that it cannot be told', () => {
  assert.equal(line('back', { squawk: '4521', online: [here] }), 'Back on VATSIM as WPT101. Check your squawk: 4521 as last assigned. Online here: LOVV_CTR 134.350.');
  assert.equal(line('back', { online: [] }), 'Back on VATSIM as WPT101. Check your squawk. Online here: nobody.');
  assert.equal(line('back'), "Back on VATSIM as WPT101. Check your squawk. Online here: can't tell.");
});

test('Step away stands left of More and is there only when the core says so', async () => {
  const s = away('back');
  const page = render({ ...s, flight: { ...s.flight!, away: undefined, canStepAway: true } });
  assert.deepEqual(page.all('.wp-action-bar__actions button.wp-button').map((b) => [b.textContent, b.className]),
    [['Step away', 'wp-button wp-button--ghost'], ['More', 'wp-button wp-button--ghost']]);
  page.click(page.button('Step away'));
  await act(async () => {});
  assert.deepEqual(page.planned, [{ type: 'away', press: 'leave' }]);
  page.update({ ...s, flight: { ...s.flight!, away: undefined, canStepAway: undefined } });
  assert.equal(page.all('.wp-action-bar__actions button.wp-button').length, 1);
});

test('each step has one filled button at most, all of one size, and its press goes to the core', async () => {
  const page = render(away('away'));
  assert.match(page.text('.wp-flight-header__network'), /^Away, offline since 20:31Z$/);
  for (const step of steps.filter((x) => x !== 'back')) {
    page.update(away(step, { here, observer: 'WPT101_OBS', mine: 'XAAAB', theirs: 'XAAAC' }));
    const buttons = page.all('.wp-ask__actions .wp-button');
    assert.ok(buttons.filter((b) => b.classList.contains('wp-button--primary')).length <= 1, step);
    assert.ok(buttons.every((b) => b.classList.contains('wp-button--lg')), step);
    const bar = awayBar(away(step, { here, mine: 'XAAAB', theirs: 'XAAAC' }))!;
    const others = bar.others ?? [];
    for (const pressed of [bar.main, ...others].filter((x) => !!x)) {
      if (others.length > 1 && others.includes(pressed)) page.click(page.button('Other ways'));
      page.click(page.button(pressed.words));
      await act(async () => {});
      assert.deepEqual(page.planned.at(-1), pressed.what, step);
    }
  }
});

test('a refusal is told, and an open ask keeps the bar', async () => {
  const s = away('away');
  const page = render(s, { plan: () => Promise.reject(new CoreError('That no longer applies. Look at the flight page.', 409, 'away-over')) });
  page.click(page.button("I'm back"));
  await act(async () => {});
  assert.match(page.text(), /That no longer applies/);
  const asks = load('vatsim-taxi-out-connect').flight!.asks!;
  assert.ok(asks.some((a) => a.state === 'current'));
  page.update({ ...s, flight: { ...s.flight!, asks } });
  assert.equal(page.all('#away').length, 0);
});
