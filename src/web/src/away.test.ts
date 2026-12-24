import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { awayBar } from './away.ts';
import { CoreError } from './answer.ts';
import { act, close, render } from './testing/dom.ts';
import { wholeCatalogue } from './testing/plugins.ts';
import { load, loadDebrief } from './testing/snapshots.ts';
import { learn } from './tools.ts';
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

test('no step needs a controller or a callsign to be drawn, and each is in one place: the card, or the word in the mark', () => {
  for (const step of steps) {
    const page = render(away(step));
    assert.equal(page.all('#away').length + page.all('.ol-net__word').length, 1, step);
    assert.doesNotMatch(page.text(), /undefined/, step);
    page.unmount();
  }
  assert.equal(awayBar(away('coordinate'))!.title, 'A controller is online here');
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
  const atc = { state: 'ok' as const, why: null, hereKnown: true, here: [], next: [next], nearUnplaced: [], spans: [] };
  assert.match(line('away', {}, { atc }), /^Top of descent in \d+ min · Next ATC LOVV_CTR, likely in 25 min$/);
  assert.match(line('away', {}, { atc: { ...atc, next: [{ ...next, minutes: null }] } }), /likely in 180 nm$/);
  assert.match(line('away', {}, { atc: { ...atc, state: 'none', next: [] } }), /No ATC seen online ahead$/);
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
  assert.equal(line('back', { online: [] }), 'Back on VATSIM as WPT101. Check your squawk. Online here: nobody.');
  assert.equal(line('back'), "Back on VATSIM as WPT101. Check your squawk. Online here: not known.");
});

test('stepping away is in the menu of the network mark, and can be pressed only when the core says so', async () => {
  const s = away('back');
  const page = render({ ...s, flight: { ...s.flight!, away: undefined, canStepAway: true } });
  page.click('.ol-net');
  page.click(page.button('Step away from VATSIM'));
  await act(async () => {});
  assert.deepEqual(page.planned, [{ type: 'away', press: 'leave' }]);
  assert.equal(page.find('.ol-net').getAttribute('aria-expanded'), 'false');
  page.update({ ...s, flight: { ...s.flight!, away: undefined, canStepAway: undefined } });
  page.click('.ol-net');
  // In cruise another reason holds it: "Available in cruise" would be wrong there.
  assert.equal(page.button('Step away from VATSIM').disabled, true);
  page.update({ ...s, stage: { ...s.stage, id: 'climb' }, flight: { ...s.flight!, away: undefined, canStepAway: undefined } });
  assert.equal(page.button('Step away from VATSIMAvailable in cruise').disabled, true);
  page.unmount();
});

test('each step has one filled button at most, all of one size, and its press goes to the core', async () => {
  const page = render(away('away'));
  assert.match(page.text('.wp-flight-header__network'), /^Away, offline since 20:31Z$/);
  for (const step of steps.filter((x) => x !== 'back')) {
    page.update(away(step, { here, observer: 'WPT101_OBS', mine: 'XAAAB', theirs: 'XAAAC' }));
    if (!page.all('#away').length) continue;
    const buttons = page.all('.ol-ask__actions .wp-button');
    assert.ok(buttons.filter((b) => b.classList.contains('wp-button--primary')).length <= 1, step);
    assert.ok(buttons.every((b) => b.classList.contains('wp-button--sm')), step);
    const bar = awayBar(away(step, { here, mine: 'XAAAB', theirs: 'XAAAC' }))!;
    const others = bar.others ?? [];
    const all = [bar.main, ...others].filter((x) => !!x);
    for (const pressed of [bar.main, ...others].filter((x) => !!x)) {
      if (others.length > 1 && all.length > 1 && others.includes(pressed)) page.click(page.button('Other ways'));
      page.click(page.button(pressed.words));
      await act(async () => {});
      assert.deepEqual(page.planned.at(-1), pressed.what, step);
    }
  }
});

const dropped = (step: AwayView['step'] = 'away', more: Partial<AwayView> = {}, change: Partial<NonNullable<Snapshot['flight']>> = {}) =>
  away(step, { unasked: true, ...more }, change);

test('a connection that ended says what is known, and asks to reconnect or stay off', async () => {
  const words = (s: Snapshot) => { const b = awayBar(s)!; return [b.title, b.line]; };
  const why = "wayPoint doesn't see why the connection ended.";
  const looks = `${why} Reconnect connects vPilot as WPT101 and looks for your flight plan.`;
  const plain = `${looks} If it is gone, wayPoint files SimBrief's plan once.`;
  assert.deepEqual(words(dropped('away', { ifGone: 'files' })), ['Off VATSIM since 20:31Z', plain]);
  assert.match(words(dropped('back', { filed: true }))[1], /wayPoint filed your flight plan again\./);
  assert.doesNotMatch(words(dropped('back'))[1], /filed/);
  for (const [ifGone, says] of [['byHand', 'If it is gone, you file it yourself.'], ['filed', 'wayPoint has filed it once already and does not file it again.'],
    ['asks', "If there is none, wayPoint asks before it files SimBrief's plan."]] as const)
    assert.equal(words(dropped('away', { ifGone }))[1], `${looks} ${says}`);
  assert.deepEqual(words(dropped('away', { sinceUnknown: true, ifGone: 'files' })), ["Off VATSIM. Can't tell since when: wayPoint was not watching.", plain]);
  assert.equal(words(dropped('away', { noPlugin: true, why: "wayPoint's plugin is not attached to vPilot." }))[1],
    `${why} wayPoint's plugin is not attached to vPilot. Reconnect checks who is online, then shows what to enter in vPilot.`);
  assert.deepEqual(words(dropped('away', { observer: 'WPT205' })),
    ['vPilot is connected as WPT205, not WPT101', 'wayPoint does not count that as this flight. Reconnect asks again before it ends that connection.']);
  assert.deepEqual(words(dropped('away', { observer: 'WPT205', noPlugin: true })),
    ['VATSIM shows you as WPT205, not WPT101', 'wayPoint does not count that as this flight. Reconnect shows what to enter in vPilot.']);
  assert.equal(words(dropped('away', { observer: 'WPT205', quiet: true }))[1], 'vPilot is connected as WPT205, not WPT101. You chose to stay off.');
  const start = { ...load('vatsim-cruise').flight!.start!, scenario: 'vamsysVatsim' };
  assert.match(words(dropped('away', {}, { start }))[1], /Your airline may not count time off VATSIM\.$/);

  const page = render(dropped('away', {}, { offSince: '2026-01-10T20:31:20+00:00' }));
  assert.deepEqual(page.all('.ol-ask__actions .wp-button').map((b) => b.textContent).sort(), ['Reconnect', 'Stay off']);
  assert.equal(page.all('.wp-notice, .wp-banner').filter((x) => /off VATSIM since/.test(x.textContent!)).length, 0);
  assert.equal(page.text('.wp-flight-header__network'), 'Not on VATSIM');
  for (const [button, press] of [['Reconnect', 'back'], ['Stay off', 'stay']] as const) {
    page.click(page.button(button));
    await act(async () => {});
    assert.deepEqual(page.planned.at(-1), { type: 'away', press });
  }
  page.unmount();
});

test('a callsign is text, whatever it holds, and the badge does not deny a connection as another one', () => {
  const observer = '<img src=x onerror=alert(1)>';
  for (const step of ['away', 'connectedAs', 'observer'] as const) {
    const page = render(dropped(step, { observer, offline: true }));
    assert.ok(page.text().includes(observer), step);
    assert.equal(page.all('img[src="x"]').length, 0, step);
    assert.equal(page.text('.wp-flight-header__network'), 'Another callsign');
    page.unmount();
  }
});

test('staying off raises no card: the mark says it, and Reconnect is in its menu, also beside another ask', async () => {
  const quiet = { quiet: true };
  const page = render(dropped('away', quiet));
  assert.equal(page.all('#away').length, 0);
  assert.match(page.text('.wp-flight-header__network'), /^Not on VATSIM/);
  const asks = load('vatsim-taxi-out-connect').flight!.asks!;
  page.update(dropped('away', quiet, { asks }));
  assert.equal(page.all('.ol-ask').length, 1);
  page.click('.ol-net');
  page.click(page.button('Reconnect'));
  await act(async () => {});
  assert.deepEqual(page.planned, [{ type: 'away', press: 'back' }]);
  // Back has no way back to offer.
  page.update(dropped('back'));
  page.click('.ol-net');
  assert.throws(() => page.button('Reconnect'));
  page.unmount();
});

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

test('an end nobody chose comes before the other asks while it wants something, and waits behind them while it works', () => {
  const asks = load('vatsim-taxi-out-connect').flight!.asks!;
  const page = render(dropped('away', {}, { asks }));
  assert.equal(page.all('#away').length, 1);
  page.update(dropped('lookingForPlan', {}, { asks }));
  assert.equal(page.all('#away').length, 0);
  page.unmount();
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
