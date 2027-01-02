import assert from 'node:assert/strict';
import { test } from 'node:test';
import { awayBar } from './away.ts';
import { wholeCatalogue } from './testing/plugins.ts';
import { load, loadDebrief } from './testing/snapshots.ts';
import { learn } from './tools.ts';
import type { AwayView, Snapshot } from './state.ts';

const steps = ['askLeave', 'leaving', 'leaveByHand', 'away', 'checking', 'taken', 'connectedAs', 'coordinate', 'observer', 'cantTellAtc', 'filingFirst', 'planNotFiled', 'connecting', 'connectByHand',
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

test('every step names the network of its flight; the rules and pages of VATSIM keep its name', () => {
  const said = wholeCatalogue();
  said.plugins.push({ ...said.plugins.find((p) => p.id === 'vatsim')!, id: 'example-net', name: 'Example Net' });
  said.page!.scenarios.push({ ...said.page!.scenarios.find((s) => s.id === 'vamsysVatsim')!, id: 'example', network: 'example-net' });
  const more: Partial<AwayView>[] = [{}, { here, observer: 'WPT101_OBS', mine: 'XAAAB', theirs: 'XAAAC' }, { offline: true, unasked: true }, { offline: true, unasked: true, quiet: true },
    { offline: true, unasked: true, sinceUnknown: true, noPlugin: true, observer: 'WPT101_OBS' }];
  const words = (scenario: string) => steps.flatMap((step) => more.map((m) =>
    JSON.stringify(awayBar(away(step, m, { start: { ...load('vatsim-cruise').flight!.start!, scenario } })))));
  const before = words('vamsysVatsim');
  learn(said);
  const now = words('example');
  learn(null);
  assert.deepEqual(now.map((w) => w.replaceAll('Example Net', 'VATSIM')), before);
  assert.ok(now.filter((w) => w.includes('Example Net')).length > 50);
  assert.deepEqual(now.filter((w) => w.replaceAll('myVATSIM', '').replaceAll('VATSIM asks', '').includes('VATSIM')), []);
});

test('every wait after the connect has a way on, and the form opens again for who files it themselves', () => {
  const words = (step: AwayView['step'], more: Partial<AwayView> = {}) => {
    const bar = awayBar(away(step, { mine: 'XAAAB', theirs: 'XAAAC', ...more }))!;
    return [bar.main?.words, ...(bar.others ?? []).map((o) => o.words)];
  };
  const byHand = { byHand: true };
  assert.deepEqual(words('lookingForPlan'), [undefined]);
  assert.deepEqual(words('lookingForPlan', byHand), ['File it myself', 'Go on without it']);
  assert.deepEqual(words('planUnread'), [undefined, 'Go on without it']);
  assert.deepEqual(words('planUnread', byHand), ['File it myself', 'Go on without it']);
  assert.deepEqual(words('planWaits'), [undefined, 'Go on without it']);
  assert.deepEqual(words('planByHand'), ['File it myself', 'Go on without it']);
  assert.deepEqual(words('planGone'), ["File SimBrief's plan", 'File it myself', 'Go on without it']);
  assert.deepEqual(words('planChanged', byHand), ['Keep this plan', 'File it myself']);
  assert.deepEqual(words('filing', { button: 'Look at the form' }), ['Look at the form', 'Go on without it']);
  assert.deepEqual(words('filing'), [undefined]);
  assert.deepEqual(words('filingUnknown'), ['Look at myVATSIM', 'Go on without it']);
  for (const step of ['connecting', 'connectByHand'] as const) assert.deepEqual(words(step), [undefined, 'Stay away']);
});

test('what stops the return promises nothing that does not happen', () => {
  assert.equal(line('taken'), "Press I'm back again when it is free.");
  const other = awayBar(away('connectedAs', { observer: 'WPT205' }))!;
  assert.deepEqual([other.title, other.line, other.main!.words], ['vPilot is connected as WPT205', 'Connect now ends that and connects WPT101.', 'Connect now']);
});

test('a disconnect that was not saved says what to do in vPilot, and a connection that ended what is known of it', () => {
  const kept = "wayPoint can't save the flight, so it did not disconnect.";
  assert.equal(line('askLeave', { here, notSaved: true }), `${kept} Disconnect in vPilot once they agree.`);
  assert.equal(line('askLeave', { notSaved: true }), `${kept} If a controller covers you, tell them first. Then disconnect in vPilot.`);
  const ended = (more: Partial<AwayView>) => line('away', { unasked: true, ifGone: 'files', ...more });
  assert.equal(ended({}), "wayPoint doesn't know why the connection ended. Reconnect connects vPilot as WPT101 and looks for your flight plan. If it is gone, wayPoint files SimBrief's plan once.");
  assert.equal(ended({ noPlugin: true, why: 'Example reason.' }), "wayPoint doesn't know why the connection ended. Example reason. Reconnect checks who is online, then shows what to paste in vPilot.");
});

test('away says top of descent and the next ATC, each as far as it can be told', () => {
  const next = { callsign: 'LOVV_CTR', name: 'Wien', frequency: '134.350', distanceNm: 180.4, minutes: 25.2, atArrival: false };
  const atc = { state: 'ok' as const, why: null, hereKnown: true, here: [], next: [next], nearUnplaced: [], spans: [] };
  assert.match(line('away', {}, { atc }), /^Top of descent in about \d+ min · Next ATC LOVV_CTR, likely in 25 min$/);
  assert.match(line('away', {}, { atc: { ...atc, next: [{ ...next, minutes: null }] } }), /likely in 180 NM$/);
  assert.match(line('away', {}, { atc: { ...atc, state: 'none', next: [] } }), /No ATC online ahead$/);
  assert.equal(line('away', {}, { place: null }), 'Top of descent: not known · Next ATC: not known');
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
  assert.equal(line('back', { online: [] }), 'Back on VATSIM as WPT101. Check your squawk. Online here: No ATC online.');
  assert.equal(line('back'), "Back on VATSIM as WPT101. Check your squawk. Online here: not known.");
});

const dropped = (step: AwayView['step'] = 'away', more: Partial<AwayView> = {}, change: Partial<NonNullable<Snapshot['flight']>> = {}) =>
  away(step, { unasked: true, ...more }, change);

test('off without having chosen it, every step until connected offers Stay off and speaks of the connection', () => {
  for (const step of ['taken', 'connectedAs', 'coordinate', 'observer', 'cantTellAtc', 'connecting', 'connectByHand'] as const) {
    const bar = awayBar(dropped(step, { here, observer: 'WPT205' }))!;
    assert.deepEqual(bar.others?.at(-1), { words: 'Stay off', what: { type: 'away', press: 'cancel' } }, step);
    assert.doesNotMatch(JSON.stringify(bar), /Stay away|I'm back|[\u2012-\u2015]/, step);
  }
  assert.equal(awayBar(dropped('taken'))!.line, 'Press Reconnect again when it is free.');
  assert.match(awayBar(dropped('planGone', { mine: 'XAAAB', theirs: 'XAAAC' }))!.line, /^Before the connection ended it read XAAAB\. SimBrief's plan says XAAAC\.$/);
  assert.match(awayBar(dropped('planChanged', { mine: 'XAAAB', theirs: 'XAAAC', seenFiled: true }))!.line, /^It now reads XAAAB\. The filed plan read XAAAC\.$/);
  const none = awayBar(dropped('planGone', { theirs: 'XAAAC' }))!;
  assert.deepEqual([none.title, none.line], ['No flight plan of yours is on VATSIM', "SimBrief's plan says XAAAC. File SimBrief's plan files it once."]);
  assert.match(awayBar(away('planGone', { mine: 'XAAAB', theirs: 'XAAAC' }))!.line, /^When you left it read XAAAB\./);
});

test('the core says by when to be back, and the debrief holds the stretch that was flown offline', () => {
  const s = load('vatsim-away');
  const back = s.flight!.away!.backBy!;
  assert.deepEqual([s.flight!.away!.step, back.by, back.mayBeEarlier], ['away', 'topOfDescent', true]);
  assert.ok(Date.parse(back.about) > Date.parse(s.now) && back.nm > 0);
  // The bar of today says nothing of it yet.
  assert.deepEqual(awayBar(s), awayBar({ ...s, flight: { ...s.flight!, away: { ...s.flight!.away!, backBy: null } } }));

  const [stretch, ...more] = loadDebrief('example-away').aways!;
  assert.deepEqual([more.length, stretch.sinceUnknown], [0, false]);
  assert.ok(Date.parse(stretch.to!) > Date.parse(stretch.from) && stretch.toShare! > stretch.fromShare!);
  assert.deepEqual(loadDebrief('example-vatsim').aways, []);
});
