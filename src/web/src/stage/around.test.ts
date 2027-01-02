// The lines about wayPoint itself: what is said when, in which order, and which press goes with it.
import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { leftOff, leftOffMany, appsOut, asksWindows, refused, crashed, changed, otherHasHand, closing, damaged, failed, leftOpen, newer, noBackup, notThrough, installing, ready, byHand, standing, start, working } from '../testing/standing.ts';
import { debriefViews } from '../testing/debriefViews.ts';
import { unsaved } from '../testing/missingViews.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { load } from '../testing/snapshots.ts';
import type { ClosingView, PluginCatalogue, Snapshot } from '../state.ts';
import { learn } from '../tools.ts';
import { closingBanner } from '../viewModel.ts';
import { close } from '../testing/dom.ts';
import { after } from 'node:test';
import { countdownOf, moreOf } from './dialogs.ts';
import { lineText, linesOf, type AroundPage, type LinePress } from './around.ts';

after(close);
afterEach(() => learn(wholeCatalogue()));
const pc: AroundPage = { lost: false, place: 'pc', page: 'start' };
const told = (more: Partial<Snapshot>, at: Partial<AroundPage> = {}) => linesOf(start(more), { ...pc, ...at });
const ids = (more: Partial<Snapshot>, at: Partial<AroundPage> = {}) => told(more, at).map((l) => l.id);
const presses = (more: Partial<Snapshot>, at: Partial<AroundPage> = {}) => told(more, at).flatMap((l) => l.actions.map((a) => [a.press, a.args ?? null]));

const all = { ...changed, ...noBackup, ...closing('closing', working), ...newer, ...crashed };

test('the countdown is first, what needs an answer is next, and the news come last', () => {
  assert.deepEqual(ids(all), ['app', 'backup', 'closing', 'update', 'crash']);
  assert.deepEqual(ids({ ...all, ...closing('countdown', [], 8) }), ['count', 'app', 'backup', 'update', 'crash']);
  // Only Start asks about the news, and a backup never comes between the pilot and the flight.
  assert.deepEqual(ids(all, { page: 'settings' }), ['app', 'backup', 'closing', 'update']);
  assert.deepEqual(ids(all, { page: 'flight' }), ['app', 'closing']);
  assert.deepEqual(ids(all, { page: 'firstRun' }), []);
  assert.deepEqual(ids({}), []);
});

test('the disconnect that counts says what happens and which press keeps the pilot online, in the top line and in a dialog', () => {
  const s = debriefViews.disconnecting().told, [line] = linesOf(s, { ...pc, page: 'settings' }), count = countdownOf(s, false)!;
  assert.deepEqual([line.title, line.count, line.body, line.actions.map((a) => [a.label, a.press])], ['wayPoint disconnects you from VATSIM', ' in 8 s', 'Press Stop to stay online.', [['Stop', 'dis.stop']]]);
  assert.deepEqual([count.text, count.second, count.label], ['wayPoint disconnects you from VATSIM in 8 s', 'Press Stop to stay online.', 'Stop']);
  // The other countdown with a Stop keeps its own words.
  Object.assign(s.flight!.asks!.find((a) => a.countdown)!, { id: 'connect', title: 'Connecting as XAMPLE1' });
  assert.deepEqual([countdownOf(s, false)!.text, countdownOf(s, false)!.second], ['Connecting as XAMPLE1 in 8 s', undefined]);
});

test('a lost core: only that is said, and at a flight its own sentence says it', () => {
  const [only, ...rest] = told(all, { lost: true });
  assert.match(lineText(only), /^wayPoint isn't answering\./);
  assert.deepEqual([only.actions, rest], [[], []]);
  assert.deepEqual(ids(all, { lost: true, page: 'flight' }), []);
});

test('B1-R1: a lost core that could not save the flight says so once, after that what stands there may be old', () => {
  const old = "wayPoint isn't answering. What you see may be old.";
  for (const [problem, says] of [
    ['', "wayPoint can't save the flight. It keeps trying."], ['store-unreadable', "wayPoint can't use your flights file. Nothing is being saved."],
    ['backups-unavailable', "wayPoint can't read your backups. Your flights file is missing, and nothing is being saved. Another program may be holding the backups. Close it, or restart wayPoint."],
  ] as const) for (const page of ['start', 'flows', 'logbook', 'settings', 'events', 'debrief'] as const) {
    // Its backup has no line without the core, so it takes nothing away here.
    const said = linesOf(unsaved(start({ ...all, ...damaged }), problem), { ...pc, page, lost: true }).map(lineText);
    assert.deepEqual(said, [`${old} ${says}`], `${page}, ${problem}`);
  }
  for (const page of ['start', 'flows', 'logbook', 'settings', 'events', 'debrief'] as const) assert.deepEqual(told({}, { page, lost: true }).map(lineText), [old], page);
  // The sentence of a flight says it there.
  assert.deepEqual(linesOf(unsaved(load('vatsim-cruise')), { ...pc, page: 'flight', lost: true }), []);
});

test('risk 2: on a phone and in the tablet an app, a backup and an update have no press', () => {
  assert.deepEqual(presses({ ...changed, ...noBackup, ...newer }), [
    ['app.answer', { key: 'n1', start: true }], ['app.answer', { key: 'n1', start: false }], ['set.backup.again', null], ['set.backup.leave', null], ['update.press', { press: 'install' }], ['update.press', { press: 'later' }],
  ]);
  for (const page of ['start', 'settings', 'flows', 'logbook', 'debrief'] as const) assert.deepEqual(presses({ ...changed, ...noBackup, ...newer }, { place: 'device', page }), []);
  assert.deepEqual(presses({ ...failed, ...damaged }, { place: 'device' }), []);
  for (const line of told({ ...changed, ...noBackup }, { place: 'device' })) assert.match(lineText(line), /Answer on the PC\.$/);
  assert.deepEqual(told(newer, { place: 'device' }).map((l) => [l.id, l.actions]), [['update', []]]);
});

test('a damaged settings file: what is off is named by the core, on Fly and in Settings, and only the PC has the presses', () => {
  const body = 'wayPoint switched these off: Book for me with your airline, Open wayPoint on my phone or tablet.';
  for (const page of ['start', 'flight', 'settings'] as const) assert.deepEqual(told(leftOff, { page }).map((l) => [l.title, l.body]), [['Your settings file was damaged.', body]], page);
  for (const page of ['flows', 'logbook', 'debrief', 'events'] as const) assert.deepEqual(ids(leftOff, { page }), [], page);
  assert.deepEqual(presses(leftOff), [['set.leftOff.show', leftOff.leftOff![0]], ['set.leftOff.close', null]]);
  for (const at of [{ place: 'device' }, { tablet: true }] as const) assert.deepEqual(told(leftOff, at).map((l) => [l.body, l.actions]), [[`${body} Change this on the PC.`, []]]);
  assert.equal(told({ leftOff: [leftOff.leftOff![1]] })[0].body, 'wayPoint switched this off: Open wayPoint on my phone or tablet.');
  // The first start that comes of it says so too, also where nothing was read of the file.
  for (const some of [leftOff, { leftOff: [] }]) assert.deepEqual(told(some, { page: 'firstRun' }).map((l) => [l.title, l.body, l.actions]), [['Your settings file was damaged.', undefined, []]]);
  assert.deepEqual(ids({ ...all, ...leftOff }), ['app', 'backup', 'closing', 'leftOff', 'update', 'crash']);
  const [many] = told(leftOffMany);
  assert.match(many.body!, / and 2 more\.$/);
  assert.deepEqual(many.apps!.map((a) => a.label), leftOffMany.leftOff!.map((o) => o.name), 'the list has every one');
  assert.deepEqual([ids({}), ids({ leftOff: [] }), ids(leftOff, { lost: true })], [[], [], ['lost']]);
});

test('another wayPoint has the hand: every page says so, and only the PC takes it over', () => {
  for (const page of ['start', 'flight', 'settings', 'flows', 'logbook', 'debrief', 'events'] as const) assert.deepEqual(presses(otherHasHand, { page }), [['hand.take', null]], page);
  assert.equal(lineText(told(otherHasHand)[0]), 'Another wayPoint is at work on this PC. This one only shows your flight. It starts and sends nothing.');
  const [phone] = told(otherHasHand, { place: 'device' });
  assert.deepEqual([/Take over on the PC\.$/.test(lineText(phone)), phone.actions], [true, []]);
  assert.equal(lineText(told({ hand: 'takenInFlight' })[0]), 'This wayPoint follows your flight now. Close your apps and send any report yourself.');
  assert.equal(told({ hand: 'taken' }).length, 1);
});

test('the update: newer, by hand, not gone through, on its way and ready', () => {
  const [line] = told(notThrough);
  assert.deepEqual([line.tone, /The update was not installed\./.test(lineText(line))], ['caution', true]);
  // The core takes no second try of it (Updater.Fail): the download page is the way on.
  assert.deepEqual(line.actions.map((a) => a.label), ['Open the download page', 'Later']);
  const [work] = told(installing);
  assert.deepEqual([work.act, work.work, work.actions], ['act.update', true, []]);
  assert.deepEqual(presses(ready), [['update.press', { press: 'install' }]]);
  assert.match(told(byHand)[0].actions[0].href!, /^https:\/\/github\.com\/.*\/releases\/latest$/);
});

test('the same version built again is named with its build, on Start and in the line of the other pages', () => {
  const again = (u: Partial<Snapshot>): Partial<Snapshot> => ({ update: { ...u.update!, version: '1.0.22', build: 4, newBuild: true } });
  assert.match(lineText(told(again(installing))[0]), /^Getting wayPoint 1\.0\.22 build 4/);
  for (const at of [{}, { page: 'settings' }] as const) assert.match(lineText(told(again(ready), at)[0]), /^Version 1\.0\.22 build 4 is ready/);
  assert.deepEqual(presses(again(newer)), [['update.press', { press: 'install' }], ['update.press', { press: 'later' }]]);
  assert.doesNotMatch([installing, ready].map((u) => lineText(told(u)[0])).join(' '), /build/);
});

const flown = { scenario: 'justFly' } as const;
test('P1-R1: the line about the apps never stands beside or behind one about a newer wayPoint, and the tablet has it all the same', () => {
  for (const place of ['pc', 'device'] as const) {
    assert.deepEqual(ids({ ...appsOut(2), ...crashed }, { ...flown, place }), ['apps', 'crash']);
    let lines = 0;
    for (const update of [newer, installing, ready, notThrough, byHand]) {
      const all = ids({ ...appsOut(2), ...update }, { ...flown, place });
      assert.equal(all.length, 1, `${place}: ${all}`);
      if (all[0] === 'update') lines++;
    }
    assert.ok(lines >= (place === 'pc' ? 5 : 2), `${place}: ${lines} lines about a newer wayPoint`);
    for (const update of [newer, installing, ready, notThrough, byHand]) assert.deepEqual(ids({ ...appsOut(2), ...update }, { ...flown, place, tablet: true }), ['apps']);
  }
  // Both wait for the end of a flight, and one that was put away holds neither back.
  const over = { ...load('on-stand').flight!, allOver: false }, at = (closed: boolean, out: Partial<Snapshot>, more = {}) => ids({ ...out, flight: { ...over, closed } }, { ...flown, ...more });
  for (const out of [appsOut(1), newer]) assert.deepEqual([at(false, out), at(true, out)], [[], ids(out, flown)]);
  assert.deepEqual([at(false, newer, { page: 'logbook' }), at(true, newer, { page: 'logbook' })], [[], ['update']]);
  // "Later" was pressed: that line is gone, so this one may come.
  assert.deepEqual(ids({ ...appsOut(1), update: { ...newer.update!, prompt: false } }, flown), ['apps']);
  for (const page of ['flows', 'logbook', 'settings'] as const) assert.deepEqual(ids(newer, { page, tablet: true }), []);
});

test('P1-R2: the line about the apps stands on Start alone, and never while a flight is open', () => {
  for (const page of ['flight', 'firstRun', 'flows', 'logbook', 'settings', 'debrief', 'events'] as const) assert.ok(!ids(appsOut(2), { ...flown, page }).includes('apps'), page);
  for (const name of ['vatsim-ready', 'climb', 'vatsim-cruise', 'interrupted-restart', 'vatsim-away'] as const) for (const page of ['start', 'flight', 'flows', 'logbook', 'settings', 'debrief', 'events'] as const) for (const tablet of [false, true])
    assert.ok(!linesOf({ ...load(name), ...appsOut(2) } as Snapshot, { ...pc, ...flown, page, tablet }).some((l) => l.id === 'apps'), `${name}, ${page}`);
});

test('P1-R4, P1-R5: what the line says and offers: the untold apps of the chosen flow alone, in its order, and no link out', () => {
  const says = (more: Partial<Snapshot>, at: Partial<AroundPage> = flown) => told(more, at).map(lineText);
  assert.deepEqual(says(appsOut(1)), ['Example Tracker 1.4.2 is out. You have 1.4.0.']);
  assert.deepEqual(says(appsOut(2)), ['Newer versions are out: Example Tracker 1.4.2 and Example Weather 4.1.4.']);
  assert.deepEqual(says(appsOut(3)), ['Newer versions are out: Example Tracker 1.4.2, Example Weather 4.1.4 and Example Charts 3.0.']);
  assert.deepEqual(says(appsOut(4)), ['Newer versions are out: Example Tracker, Example Weather, Example Charts and 1 more.']);
  assert.deepEqual(says(appsOut(5)), ['Newer versions are out: Example Tracker, Example Weather, Example Charts and 2 more.']);
  const { apps } = appsOut(3).appUpdates!, of = (flow: string[], known = apps) => ({ appUpdates: { apps: known, flows: { justFly: flow, vamsysVatsim: ['own.3'] } } });
  assert.deepEqual(says(of(['own.2', 'other', 'own.1'])), ['Newer versions are out: Example Weather 4.1.4 and Example Tracker 1.4.2.']);
  assert.deepEqual(says(of(['own.1', 'own.2'], apps.map((a) => ({ ...a, told: a.id === 'own.1' })))), ['Example Weather 4.1.4 is out. You have 4.1.3.']);
  assert.deepEqual(says(of(['own.1']), { scenario: 'vamsysVatsim' }), ['Example Charts 3.0 is out. You have 2.9.']);
  // Nothing of the flow, a flow the core does not name, and none chosen yet.
  for (const [more, at] of [[of([]), flown], [of(['own.1'], apps.map((a) => ({ ...a, told: true }))), flown], [of(['own.1']), { scenario: 'constructor' }], [of(['own.1']), {}], [{}, flown]] as const) assert.deepEqual(says(more, at), []);
  const [line] = told(appsOut(2), flown), later = { label: 'Not now', press: 'fly.apps.later', args: { scenario: 'justFly' } };
  assert.deepEqual([line.tone, line.icon, line.actions], ['plain', 'info', [{ label: 'Show in Flows', press: 'fly.apps.show', args: { scenario: 'justFly', app: 'own.1' } }, later]]);
  for (const at of [{ place: 'device' }, { tablet: true }, { place: 'device', tablet: true }] as const) assert.deepEqual(told(appsOut(2), { ...flown, ...at })[0].actions, [later]);
});

test('a newer wayPoint is named in Flows, the Logbook and Settings without a press, and not while a flight is open', () => {
  for (const page of ['flows', 'logbook', 'settings'] as const) for (const [update, says] of [[newer, /^wayPoint .* is out$/], [ready, /^Version .* is ready$/]] as const) {
    const [line, ...rest] = told(update, { page });
    assert.match(lineText(line), says);
    assert.deepEqual([line.actions, rest], [[], []]);
  }
  assert.deepEqual(ids(installing, { page: 'settings' }), []);
  assert.deepEqual(ids(newer, { page: 'debrief' }), []);
  assert.deepEqual(linesOf({ ...load('vatsim-cruise'), ...newer } as Snapshot, { ...pc, page: 'logbook' }).filter((l) => l.id === 'update'), []);
});

test('a flight that was interrupted says that it can not be saved, an open one has its own sentence for it', () => {
  const failing = (s: Snapshot, problem: string | null): Snapshot => ({ ...s, backup: { state: 'replacing' }, recorder: { ...s.recorder, state: 'failed', problem } }) as Snapshot, flight = { ...pc, page: 'flight' } as const;
  for (const [problem, says] of [[null, /can't save the flight/], ['store-unreadable', /can't use your flights file/], ['backups-unavailable', /can't read your backups/]] as const) {
    assert.match(linesOf(failing(load('interrupted-restart'), problem), flight).map(lineText).join(), says);
    assert.deepEqual(linesOf(failing(load('vatsim-cruise'), problem), flight).filter((l) => l.id === 'recorder'), []);
  }
});

test('closing: only what the core tells, and each app with its own state and why', () => {
  const [line] = told(closing('closing', working));
  assert.deepEqual([line.act, line.work, line.apps], ['act.closing', true, [{ label: 'Example Tracker', text: 'Closing' }, { label: 'Example Weather', text: "Waits: its flight isn't reported yet" }]]);
  assert.deepEqual(told(closing('left', leftOpen))[0].title, 'Still open: Example Weather.');
  assert.deepEqual(presses(closing('held')), [['close.keep', { round: 3 }]]);
  // Only a pause: the countdown goes on once wayPoint can tell, so nothing says that they stay open.
  assert.equal(lineText(told(closing('held'))[0]), "MSFS closed. wayPoint doesn't know if it is back, so it waits before closing your apps.");
  assert.deepEqual(presses(closing('flightCantTell')), []);
});

test('the countdown names what Windows will ask about, and only with the setting on', () => {
  const at = (s: Snapshot) => { const [line] = linesOf(s, pc); return [line.title, line.count, line.body]; };
  assert.deepEqual(at(asksWindows()), ['MSFS closed. Closing your apps', ' in 12 s', 'Windows will ask once for administrator rights, to close Example Tracker and Example Weather.']);
  assert.equal(at(asksWindows(false))[2], undefined);
  const none = asksWindows(); delete none.closing!.administrator;
  assert.equal(at(none)[2], undefined);
  // The press after "Stop for tonight" brings the same question.
  const asks = (on: boolean) => { const s = asksWindows(on); s.closing = { ...s.closing!, state: 'asks', secondsLeft: null, stays: { booking: true, flightPlan: false, disconnects: false } }; return at(s); };
  assert.deepEqual(asks(true), ['Stopped for tonight.', undefined, 'Your booking stays. Windows will ask once for administrator rights, to close Example Tracker and Example Weather.']);
  assert.equal(asks(false)[2], 'Your booking stays.');
});

test('the setting is offered on the PC while it is off, and only for an app it would close', () => {
  const at = (tools: typeof refused, more: Partial<AroundPage> = {}, on = false) => { const s = start(closing('left', tools)), [line] = linesOf(on ? { ...s, setup: { ...s.setup, closeAdministrators: true } } : s, { ...pc, ...more }); return [line.body, line.actions.map((a) => a.press)]; };
  const none = [undefined, []];
  assert.deepEqual(at(refused), ['They run as administrator. wayPoint can close them too.', ['close.setting']]);
  assert.deepEqual(at(refused.slice(1)), ['It runs as administrator. wayPoint can close it too.', ['close.setting']]);
  assert.deepEqual(at([refused[0], ...leftOpen]), ['Example Tracker runs as administrator. wayPoint can close it too.', ['close.setting']]);
  for (const more of [{ place: 'device' }, { tablet: true }] as const) assert.deepEqual(at(refused, more), ['They run as administrator.', []]);
  assert.deepEqual(at(refused, {}, true), none);
  for (const why of ['noWindow', 'asking', 'declined'] as const) assert.deepEqual(at(refused.map((t) => ({ ...t, why }))), none, why);
  assert.deepEqual(at(refused.map(({ administrator, ...t }) => t)), none, 'not seen, so not said');
});

test('with the setting on, an app left open says why and what to do, and what is wrong with the helper is said once', () => {
  const at = (why: (typeof refused)[number]['why'], on = true) => { const s = start(closing('left', refused.map((t) => ({ ...t, why })))), [line] = linesOf({ ...s, setup: { ...s.setup, ...(on && { closeAdministrators: true }) } }, pc); return [line.body, ...new Set(line.apps!.map((a) => a.text))]; };
  assert.deepEqual(at('refused'), [undefined, "Left open: Windows wasn't asked about it this time; close it yourself"]);
  assert.deepEqual(at('declined'), [undefined, "Left open: you didn't say Yes to Windows; close it yourself"]);
  assert.deepEqual(at('stillOpen'), [undefined, "Left open: didn't close; close it yourself"]);
  assert.deepEqual(at('noHelper'), ["wayPoint's helper for closing apps is missing or was changed. Install wayPoint again.", "Left open: wayPoint's helper didn't start"]);
  assert.equal(at('refused', false)[1], 'Left open: runs as administrator');
});

test('at the gate: the flight is kept, one press stops it, and on its own page nothing stands twice', () => {
  const gate = (name: Parameters<typeof load>[0], page: AroundPage['page'], at: 'simGone' | 'allGone' | 'longAgo' = 'simGone') => { const s = load(name); s.flight!.atGate = at; return linesOf(s, { ...pc, page }).find((l) => l.id === 'gate')!; };
  for (const name of ['starting-tools', 'starting-sim-closed'] as const) {
    const start = gate(name, 'settings');
    assert.deepEqual([lineText(start), start.actions.map((a) => a.press)], ['MSFS closed. Your flight and your apps are kept.', ['more.tonight']]);
  }
  const own = gate('starting-sim-closed', 'flight'), cut = gate('interrupted-sim-closed', 'flight');
  assert.deepEqual([lineText(own), own.actions], ['Your flight and your apps are kept.', []]);
  assert.deepEqual([lineText(cut), cut.actions.map((a) => a.label)], ['Your flight and your apps are kept.', []]);
  // An interrupted flight has one way out, wherever it is said.
  assert.deepEqual(gate('interrupted-sim-closed', 'settings').actions, []);
  const ended = load('interrupted-sim-closed');
  ended.flight!.atGate = 'simGone';
  assert.equal(moreOf(ended, false).ending, null);
  // A flight of yesterday says so on every page, and waits for the pilot.
  for (const page of ['settings', 'flight'] as const) {
    const old = gate('starting-tools', page, 'longAgo');
    assert.deepEqual([lineText(old), old.actions.map((a) => a.press)], ['This flight is more than 12 hours old. wayPoint does nothing for it until you press Go on.', page === 'flight' ? ['more.goOn'] : ['more.goOn', 'more.tonight']]);
  }
  // After a restart without MSFS nobody saw it close.
  assert.deepEqual([lineText(gate('starting-gone', 'settings', 'allGone')), gate('starting-gone', 'flight', 'allGone')], ['Your flight is kept.', undefined]);
});

test('risks 3 and 4: after "Stop for tonight" only what is known to stay is named, and that closing disconnects', () => {
  const asks = (stays: ClosingView['stays']) => told({ closing: { state: 'asks', round: 3, secondsLeft: null, tools: [], stays } as ClosingView })[0];
  const none = asks({ booking: false, flightPlan: false, disconnects: false });
  assert.deepEqual([none.title, none.body, none.actions.map((a) => [a.label, a.press, a.args])], ['Stopped for tonight.', undefined, [['Close the apps', 'close.now', { round: 3 }], ['Keep them open', 'close.keep', { round: 3 }]]]);
  assert.equal(asks({ booking: true, flightPlan: false, disconnects: false }).body, 'Your booking stays.');
  assert.equal(asks({ booking: false, flightPlan: true, disconnects: true }).body, 'Your flight plan on VATSIM stays. Closing the apps also disconnects vPilot.');
  assert.equal(asks({ booking: true, flightPlan: true, disconnects: false }).body, 'Your booking and your flight plan on VATSIM stay.');
});

test('risk 4: names come from the catalogue, else a plain word stands there, and a name is text', () => {
  const left = load('closing-left-open'), title = () => linesOf(left, { ...pc, page: 'settings' })[0].title;
  // The shipped catalogue: what today's line says.
  assert.equal(title().replace(/\.$/, ''), closingBanner(left, false, () => {})!.title.replace(/\.$/, ''));
  const shipped = wholeCatalogue(), page = shipped.page!;
  const invented: PluginCatalogue = { ...shipped, plugins: shipped.plugins.map((p) => ({ ...p, name: `Example ${p.id}` })) };
  learn(invented);
  assert.equal(title(), 'Still open: Example pegasus, Example activeSky.');
  learn({ plugins: shipped.plugins.filter((p) => p.id !== 'activeSky'), page: { ...page, tiles: page.tiles.filter((t) => t.id !== 'activeSky'), about: page.about.filter((a) => a.id !== 'activeSky') } });
  assert.doesNotMatch(title(), /activeSky|undefined|null/);
  assert.match(title(), /, an? \w+\.$/);
  for (const none of [null, { plugins: [], page: { about: [], tiles: [], scenarios: [], asks: {} } as never }]) {
    learn(none);
    assert.doesNotMatch(title(), /pegasus|activeSky|undefined|null/i);
    assert.match(linesOf(left, pc)[0].apps![0].label, /^\p{Lu}/u);
  }
});

// ---- V1b.3: what a line offers, it has; and what it has, the core takes

/** What a sentence promises, and the press that keeps it. */
const OFFERS: [says: RegExp, label: string][] = [
  [/\btry again\b/i, 'Try again'], [/Start it\?/, 'Start'], [/Restart to update\./, 'Restart'], [/from the download page\./, 'Open the download page'], [/The newest good backup is from/, 'Use it'],
];
/** Whether the core takes this press in this state: AppStarts.Answer, ToolClosing.Keep, Updater.Install and Later, and the backup's own states. */
function takes(s: Snapshot, { press, args = {}, href }: LinePress): boolean {
  const a = args as { key?: string; start?: boolean; round?: number; press?: string; at?: string }, app = s.appNotices?.[0], u = s.update, b = s.backup;
  switch (press) {
    case 'app.answer': return a.key === app?.key && (!a.start || app?.kind === 'changed' || app?.why === 'needsAdmin');
    case 'close.keep': return ['countdown', 'held', 'asks'].includes(s.closing?.state ?? '') && a.round === s.closing?.round;
    case 'close.now': return s.closing?.state === 'asks' && a.round === s.closing.round;
    case 'more.goOn': return s.flight?.atGate === 'longAgo';
    case 'more.tonight': return !!s.flight?.atGate;
    case 'update.press': return a.press === 'later' ? u?.state === 'newer' : a.press === 'install' && (u?.state === 'ready' || (u?.state === 'newer' && !!u.inApp));
    case 'update.page': return u?.state === 'newer' && !!href;
    case 'set.leftOff.show': case 'set.leftOff.close': return !!s.leftOff;
    case 'set.backup.again': return b?.state === 'failed';
    case 'set.backup.use': return b?.state === 'damaged' && a.at === b.at;
    case 'set.backup.leave': return ['failed', 'damaged', 'beside'].includes(b?.state ?? '');
    case 'fly.apps.later': return !!s.appUpdates?.apps.some((x) => !x.told && s.appUpdates!.flows[(args as { scenario: string }).scenario].includes(x.id));
    // The page opens Flows by itself.
    case 'fly.apps.show': case 'close.setting': return true;
    case 'hand.take': return s.hand === 'other';
    case 'report.crash': case 'report.crashSeen': return !!s.crashedLastTime;
    default: return false;
  }
}
const faultsOf = (s: Snapshot, at: AroundPage): string[] => linesOf(s, at).flatMap((line) => {
  const text = lineText(line), labels = line.actions.map((a) => a.label), sent = line.actions.map((a) => JSON.stringify([a.press, a.args ?? null, a.href ?? null])), sentences = text.split(/(?<=[.?]) /);
  return [
    // What an app on the PC asks is answered there: a phone says so in place of the offer.
    ...OFFERS.filter(([says, label]) => says.test(text) && !labels.includes(label) && !/Answer on the PC\.$/.test(text)).map(([, label]) => `"${text}" has no ${label}`),
    ...(/Answer on the PC\.$/.test(text) && labels.length ? [`"${text}" has a press`] : []),
    ...line.actions.filter((a) => !takes(s, a)).map((a) => `"${text}": the core refuses ${a.label}`),
    ...(new Set(sent).size < sent.length || new Set(labels).size < labels.length ? [`"${text}" has a press twice`] : []),
    ...(new Set(sentences).size < sentences.length ? [`"${text}" says a sentence twice`] : []),
  ];
});
const whys = ['needsAdmin', 'missing', 'refused', 'cantTell', 'badOptions'] as const;
const notice = (why: typeof whys[number]): Partial<Snapshot> => ({ appNotices: [{ ...failed.appNotices![0], why }] });

test('V1b.3: in every scene of the lines what is offered in words has its press, the core takes each press, and nothing stands there twice', () => {
  const cases: [string, Snapshot][] = [
    ...Object.entries(standing).map(([name, { told: s }]): [string, Snapshot] => [name, s]),
    ...whys.map((why): [string, Snapshot] => [why, start(notice(why))]),
    ...(['countdown', 'held', 'closing', 'left', 'flightCantTell'] as const).map((state): [string, Snapshot] => [state, start(closing(state, leftOpen, 8))]),
  ];
  assert.ok(cases.length > 20);
  let seen = 0;
  for (const [name, s] of cases) for (const page of ['start', 'flight', 'settings', 'flows', 'logbook', 'debrief', 'events'] as const) for (const place of ['pc', 'device'] as const) {
    assert.deepEqual(faultsOf(s, { lost: false, place, page, ...flown }), [], `${name}, ${page}, ${place}`);
    seen += linesOf(s, { lost: false, place, page, ...flown }).length;
  }
  assert.ok(seen > 100, `${seen} lines`);
  // The rules find what they are for: the update as the core never tells it, and a press for a file that is not there.
  const line = linesOf(start(notice('missing')), pc)[0];
  assert.equal(takes(start(notice('missing')), { ...line.actions[0], args: { key: 'n2', start: true } }), false);
  assert.equal(takes(start(notThrough), { label: 'Update and restart', press: 'update.press', args: { press: 'install' } }), false);
});

test('V1-R1: every failed start has a way on at the PC, and a second try only where the core makes one', () => {
  for (const why of whys) assert.deepEqual(told(notice(why))[0].actions.map((a) => [a.label, a.args]), why === 'needsAdmin'
    ? [['Try again', { key: 'n2', start: true }], ['Not now', { key: 'n2', start: false }]] : [['Close', { key: 'n2', start: false }]], why);
  assert.equal(lineText(told(failed, { place: 'device' })[0]), "Example Tracker didn't start. It asks for administrator rights and Windows' prompt was not accepted. Answer on the PC.");
});
