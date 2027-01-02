// What the page of today told before a flight and while Dispatch runs, on the line: how each ask ends, what is pressed at the airline, whose a
// value is, what comes next, and which off blocks is shown. Only what is true: wayPoint "sees" where the core really looks.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import type { PlanAsk, Snapshot } from '../state.ts';
import { dispatchViews } from '../testing/dispatchViews.ts';
import { load } from '../testing/snapshots.ts';
import { stageViews, stations } from '../testing/stageViews.ts';
import { answers } from '../testing/wire.ts';
import { activities } from '../wire/activities.ts';
import { live } from '../wire/select.ts';
import type { Activities } from './activity.ts';
import { stageModel, type StageDrawing } from './model.ts';
import { closes } from './asks.ts';
import { inOrder } from './stepNote.ts';
import type { Page } from './values.ts';

const page: Page = { lost: false, acts: activities as Activities };
const now = (s: Snapshot, more: Partial<Page> = {}): StageDrawing => { const m = stageModel(s, { ...page, ...more }); assert.ok(m.built); return m; };
const current = (s: Snapshot) => s.flight!.asks!.find((a) => a.state === 'current')!;
/** The flight with its ask in front changed. */
function asks(name: Parameters<typeof load>[0], change: Partial<PlanAsk> = {}, also: (s: Snapshot) => void = () => {}): Snapshot {
  const s = load(name);
  Object.assign(current(s), change);
  also(s);
  return s;
}
/** The ask that is in front, whatever stands beside it. */
const second = (s: Snapshot, more: Partial<Page> = {}) => { const d = now(s, more), id = current(s).id; return (d.step?.questions?.find((q) => q.key === id)?.sentence ?? d.sentence)?.second ?? ''; };
const list = (d: StageDrawing, wire: string) => Object.fromEntries(d.values.find((v) => v.wire === wire)!.more.rows.map((r) => [r.label, r.text]));
const stop = (d: StageDrawing, id: string) => Object.fromEntries((d.stops[id]?.rows ?? []).map((r) => [r.label, r.text]));

test('F3: each ask says how it ends', () => {
  const cases: [string, Snapshot, RegExp][] = [
    ['filing by hand', asks('vatsim-submit'), /wayPoint will see it, about 2 min after you file it\.$/], ['on the booking', asks('vamsys-submit'), /wayPoint will see it, about 2 min after you file it\.$/],
    ['filing stopped', dispatchViews.failed()[0], /^Look over the form, then file it there\. wayPoint will see it\.$/], ['filed, perhaps', asks('vatsim-file-pressed', { window: 'stopped', mayBeFiled: true, open: 'Look at myVATSIM', line: "wayPoint doesn't know if the plan was filed. Look on myVATSIM first.", activity: { at: 'cantTell', since: '2026-01-10T10:00:00+00:00' } }), /^Look on myVATSIM first\. VATSIM doesn't show it yet\. wayPoint keeps looking\.$/],
    ['connect', asks('vatsim-connect'), /^wayPoint will see it\.$/],
    ['the aircraft', asks('vatsim-connect', { id: 'loadAtOrigin', line: 'Load it.' }), /wayPoint will see it\.$/],
    ['the plan by hand', asks('plan-make'), /Nothing is read until you press\.$/], ['the booking by hand', asks('vamsys-book'), /then press Create Booking\. wayPoint reads the plan once you say it is booked\.$/], ['a booking whose tip says nothing of it', asks('vamsys-book', { line: 'Choose your flight in your browser.' }), /wayPoint reads the plan once you say it is booked\.$/],
    ['the booking in the window', dispatchViews.notPressed()[0], /wayPoint will see a booking you make\.$/], ['a jumpseat', asks('vamsys-jumpseat'), /Press Done, or it closes when your booking is seen\.$/],
    ['the tracker', asks('vamsys-refresh'), /^Your booking is ready\. wayPoint can't check this\. Press Done when it shows\.$/], ['the start in the tracker', asks('vamsys-pegasus-start'), /wayPoint will see it\.$/],
    ['at the brake, seen', asks('vamsys-pegasus-amber'), /or press Done if it is tracking\. wayPoint will see it\.$/], ['the start said done', asks('vamsys-pegasus-start', { line: "Pegasus hasn't started the flight. Start it there, or press Done again to close this." }), /to close this\. wayPoint will see it\.$/],
    ['at the brake', asks('vamsys-pegasus-amber', { kind: 'done' }), /or press Done if it is tracking\. wayPoint can't check this\.$/],
  ];
  for (const [name, s, says] of cases) assert.match(second(s), says, name);
});

test('two countdowns on one screen: both say Stop, and a screen reader says which one it stops', () => {
  const [s] = dispatchViews.counts();
  s.pegasus = { flightId: s.flight!.id, step: 'refresh', round: 3, secondsLeft: 8 };
  const stops = now(s).step!.questions!.flatMap((q) => [q.quiet, ...q.ways]).filter((b) => b?.icon === 'stopped').map((b) => [b!.press, b!.label, b!.name]);
  assert.deepEqual(stops, [['deb.leave', 'Stop', 'Stop: the step in Pegasus'], ['dis.stop', 'Stop', 'Stop: connecting']]);
});

test('a filing is looked for only until the aircraft moves', () => {
  const says = (moved: boolean, mayBeFiled = true) => { const s = asks('vatsim-file-pressed', { window: mayBeFiled ? 'stopped' : undefined, mayBeFiled, line: 'Example line.' }, (x) => { x.flight!.active = moved; }); return closes({ s, ask: current(s), flight: s.flight!.id, lost: false, works: false }); };
  assert.deepEqual([says(false), says(true)], ["VATSIM doesn't show it yet. wayPoint keeps looking.", "VATSIM doesn't show it yet."]);
  assert.deepEqual([says(false, false), says(true, false)], ['wayPoint will see it, about 2 min after you file it.', null]);
});

const NOT_PRESSED = { line: 'Example line.', activity: { at: 'pageChanged', since: '2026-01-10T10:00:00+00:00' } };
test("the tracker's asks in the core's own words keep their title, also where a job stands beside them", () => {
  const flow = readFileSync(new URL('../../../WayPoint.Core/Plans/PlanFlow.cs', import.meta.url), 'utf8');
  const activity = { at: 'stopped', since: '2026-01-10T10:00:00+00:00' }, says = (s: Snapshot) => { const { text, second } = now(s).sentence!; return [text, second]; };
  for (const [name, title, line, ends] of [
    ['vamsys-refresh', 'Refresh Pegasus.', 'Your booking is ready.', "wayPoint can't check this. Press Done when it shows."], ['vamsys-pegasus-start', 'Start the flight in Pegasus.', 'Press Next, then Start Flight there.', 'wayPoint will see it.'],
  ] as const) {
    assert.ok(flow.includes(`"${line}"`), line);
    for (const change of [{}, { activity }]) assert.deepEqual(says(asks(name, change)), [title, `${line} ${ends}`], name);
  }
  // What it says of the handling stands alone, and then the booking is named.
  assert.deepEqual(says(asks('vamsys-refresh', { activity, line: 'wayPoint needs you: press refresh in Pegasus.' })), ['Press refresh in Pegasus.', 'Press Done when your booking shows.']);
  assert.equal(second(asks('vamsys-refresh', { activity, line: 'wayPoint needs you: open wayPoint, or press refresh in Pegasus yourself.' })), 'Press Done when your booking shows.');
  assert.equal(second(asks('vamsys-refresh', { activity, line: 'wayPoint needs you: refresh Pegasus so your booking shows.' })), 'Press Done when it shows.');
  for (const line of ['The flight may already be started. Look in Pegasus first.', 'Look in Pegasus first. It may already be tracking.', 'Pegasus has another flight loaded, not this one. wayPoint presses nothing there.',
    'Pegasus asks you something. Answer it there: wayPoint presses nothing until then.', "wayPoint needs you: open this flight's booking in Pegasus."]) {
    const said = says(asks('vamsys-refresh', { activity, line })).join(' ');
    assert.ok(said.endsWith("wayPoint can't check this.") && !/press Done/i.test(said), said);
  }
  // Only the refresh ends with a booking that shows.
  for (const name of ['vatsim-submit', 'vatsim-connect'] as const) assert.doesNotMatch(second(asks(name, { kind: 'done', canDone: true })), /shows/, name);
});

test('risk 1: no line says that wayPoint sees what it can\'t', () => {
  const sees = /wayPoint will see (it|a booking)/;
  // The plugin of the network is off: the pilot says that it is done.
  for (const name of ['vatsim-submit', 'vatsim-connect'] as const) assert.match(second(asks(name, { kind: 'done', canDone: true })), /wayPoint can't check this\. Press Done when it is done\.$/, name);
  // Nobody has the data of the network now.
  for (const name of ['vatsim-submit', 'vatsim-connect'] as const) assert.doesNotMatch(second(asks(name, {}, (s) => { s.flight!.network!.why = 'No fresh answer from VATSIM.'; })), sees, name);
  // No page of the airline is open, or a booking may be made already.
  for (const at of ['closed', 'noRuntime', 'limited', 'cantTell', 'alreadyBooked', 'bookingOpen']) assert.doesNotMatch(second(asks('vamsys-window-stopped', { line: 'Example line.', activity: { at, since: '2026-01-10T10:00:00+00:00' } })), sees, at);
  // The core is gone, or wayPoint is at it itself.
  for (const name of ['vatsim-submit', 'vatsim-connect', 'vamsys-refresh'] as const) assert.doesNotMatch(JSON.stringify(now(load(name), { lost: true }).sentence), /will see it|can't check this/, name);
  // The same of a question that stands with others, whose sentence stays while the core is lost.
  const own = (s: Snapshot, more: Partial<Page> = {}) => { const q = now(s, more).step!.questions!.find((x) => x.key === current(s).id)!; assert.ok(q.sentence.text); return q.sentence.second ?? ''; };
  assert.match(own(dispatchViews.count()[0]), sees);
  assert.doesNotMatch(own(dispatchViews.count()[0], { lost: true }), sees);
  // The page of the airline is open, with the press not made, and then with one that may have been.
  assert.match(second(asks('vamsys-window-stopped', NOT_PRESSED)), sees);
  assert.doesNotMatch(second(asks('vamsys-window-stopped', { ...NOT_PRESSED, mayBeBooked: true })), sees);
  let walked = 0;
  for (const [name, answer] of answers().live) {
    const s = answer as Snapshot, m = stageModel(s, page), ask = m.built && (live.asks(s) ?? []).find((a) => a.state === 'current');
    if (!m.built || !ask) continue;
    walked++;
    const says = (m.step?.questions?.find((q) => q.key === ask.id)?.sentence ?? m.sentence)?.second ?? '';
    if (ask.kind !== 'seen') assert.doesNotMatch(says, /wayPoint will see it/, name);
    // Nothing is said twice.
    assert.ok((says.match(/press Done/gi) ?? []).length < 2 && (says.match(/wayPoint (will see|sees) it/g) ?? []).length < 2, `${name}: ${says}`);
  }
  assert.ok(walked > 20, `${walked}`);
});

const ENDS = 'Then press';
const values = (s: Snapshot) => { const d = now(s); return [...(d.step?.copies ?? []), ...(d.step?.questions ?? []).flatMap((q) => q.copies)]; };
test('F4: the press at the airline is the last of the values, and is not one to copy', () => {
  const all = values(asks('vamsys-window-stopped'));
  assert.deepEqual(all.at(-1), { name: ENDS, shown: 'Create Booking', copied: null });
  assert.ok(all.slice(0, -1).every((c) => c.copied));
});

test('risk 2: it is not named where a booking is there or may be, while wayPoint books, or in a filing', () => {
  const none = (s: Snapshot, of: string) => assert.ok(!values(s).some((c) => c.name === ENDS), of);
  none(asks('vamsys-window-stopped', { mayBeBooked: true }), 'it may be made');
  for (const at of activities['act.book'].aside.concat('cantTell' as never, 'pressed' as never)) none(asks('vamsys-window-stopped', { activity: { at, since: '2026-01-10T10:00:00+00:00' } }), at);
  for (const name of ['vamsys-window-working', 'vamsys-window-booked', 'vamsys-submit', 'plan-make', 'vatsim-connect'] as const) none(load(name), name);
});

test('trying again is called a look only where it books nothing, and no two presses of the booking have one name', () => {
  const said = (s: Snapshot) => { const { buttons, step } = now(s); return [buttons.filled, buttons.quiet, ...(step?.ways ?? [])].flatMap((p) => (p ? [{ press: p.press, label: p.label }] : [])); };
  const retry = (s: Snapshot) => said(s).find((p) => p.press === 'dis.retry')?.label, look = 'Look for the booking', page = 'Look at vAMSYS';
  for (const view of ['unsure', 'looked', 'earlier', 'earlierLooked', 'refused', 'pageUnknown'] as const) assert.equal(retry(dispatchViews[view]()[0]), look, view);
  // These may book: no press was made, or the note is read again first.
  for (const view of ['notPressed', 'locked', 'unread'] as const) assert.equal(retry(dispatchViews[view]()[0]), 'Try again', view);
  const at = (state: string, more: Partial<PlanAsk> = {}) => asks('vamsys-window-stopped', { line: 'Example line.', open: page, canRetry: true, mayBeBooked: true, activity: { at: state, since: '2026-01-10T10:00:00+00:00' }, ...more });
  const openPress = { of: 'flight', button: 'Create Booking', at: '2026-01-10T10:00:00+00:00', mayEnd: true } as const;
  const title = 'Check your booking in vAMSYS', note = { of: 'note', button: 'Create Booking', at: null, mayEnd: false } as const;
  assert.deepEqual([{}, { openPress: note, title }, { openPress }, { title }].map((more) => retry(at('alreadyBooked', more))), ['Try again', 'Try again', look, look]);
  assert.equal(retry(at('otherAirline', { title, open: undefined })), look);
  // While the site has a fault, and only where it books nothing.
  const until = '2026-01-10T10:02:00+00:00';
  assert.deepEqual([{ openPress }, { title }, {}, { openPress: note, title }].map((more) => retry(at('cantTell', { until, ...more }))), ['Check again', 'Check again', 'Try again', 'Try again']);
  // While the plan is read the step's own table has the press.
  const reads = (more: Partial<PlanAsk>) => { const s = dispatchViews.looked()[0]; Object.assign(current(s), more); s.flight!.planRead = { state: 'checking' } as never; return retry(s); };
  assert.deepEqual([reads({}), reads({ until }), reads({ until, openPress: undefined, title: 'Book your flight in vAMSYS' })], [look, 'Check again', 'Try again']);
  for (const [view, make] of Object.entries(dispatchViews)) { const labels = said(make()[0]).map((p) => p.label); assert.equal(new Set(labels).size, labels.length, `${view}: ${labels.join(', ')}`); }
});

test('F5: what the tracker does with an older booking stands where one is open, and nowhere else', () => {
  const says = 'Pegasus flies your oldest open booking first.', at = (state: string, more: object = {}) => asks('vamsys-window-stopped', { line: 'Example line.', activity: { at: state, since: '2026-01-10T10:00:00+00:00' }, ...more });
  for (const s of [at('bookingOpen'), at('alreadyBooked', { mayBeBooked: true })]) {
    assert.equal(second(s).split(says).length, 2, current(s).activity!.at);
    s.flight!.flow = s.flight!.flow!.filter((id) => !/pegasus/.test(id));
    assert.ok(!second(s).includes(says), 'no tracker is in the flow');
  }
  const others = ['yours', 'signedOut', 'noFlight', 'differs', 'closed', 'cantTell', 'notPressed'].map((state) => at(state));
  for (const s of [...others, asks('vamsys-book'), dispatchViews.book()[0], dispatchViews.bookSent()[0], asks('vamsys-window-booked'), asks('plan-make')]) assert.ok(!second(s).includes(says), current(s).line);
});

test('the lines of a wait keep the words by which the page knows that wayPoint goes on', () => {
  for (const view of ['file', 'bookYours'] as const) assert.doesNotMatch(second(dispatchViews[view]()[0]), /wayPoint (will see|sees)|Nothing is read/, view);
  const sent = now(dispatchViews.bookSent()[0]).sentence!;
  assert.deepEqual([sent.text, sent.second], ['wayPoint pressed Create Booking.', 'Waiting for vAMSYS to show your booking. If none shows within a minute, wayPoint says so here.']);
  assert.doesNotMatch(now(dispatchViews.book()[0]).sentence!.text, /^Waiting/);
});

test('F17: a plan that could not be read says that the booking is kept, and only where one is made', () => {
  const failed = (s: Snapshot) => { s.flight!.plan = null; s.flight!.planRead = { state: 'failed', message: 'SimBrief gave no answer.' } as never; return s; };
  const booked = failed(asks('vamsys-window-booked', { reads: true }));
  assert.match(second(booked), /^Your booking is kept\./);
  assert.equal(now(booked).sentence!.text, 'SimBrief gave no answer.');
  // Without an ask the same is said of the read.
  const alone = structuredClone(booked);
  alone.flight!.asks = alone.flight!.asks!.map((a) => (a.id === 'makePlan' ? { ...a, state: 'waiting', window: 'booked' } : a));
  assert.match(JSON.stringify(now(alone)), /Your booking is kept\./);
  for (const name of ['plan-make', 'vamsys-window-stopped'] as const) assert.doesNotMatch(JSON.stringify(now(failed(load(name)))), /booking is kept/, name);
});

test('off blocks: the head has the time of the plan, says that it is the plan\'s, and keeps the pilot\'s own in its list', () => {
  let both = 0;
  for (const [name, answer] of answers().live) {
    const m = stageModel(answer as Snapshot, page);
    if (!m.built) continue;
    const head = m.values.find((v) => v.wire === 'dis.dep'), gate = m.line.nodes.find((n) => n.id === 'off'), planned = live.planOffBlocks(answer as Snapshot);
    if (!head || !gate || !planned) continue;
    both++;
    assert.deepEqual([head.figure, gate.time], [planned.slice(11, 16), null], `${name}: it stands once, in the value`);
    assert.equal(head.tag?.text, 'plan', name);
  }
  assert.ok(both > 5, `${both}`);
  assert.equal(list(now(dispatchViews.fill()[0]), 'dis.dep')['Before the plan'], '11:00Z, your choice on Fly');
  // A time nobody chose is not called a choice; from the booking's press on it is the booking's.
  const says = (view: () => Snapshot, source: 'soonest' | 'booking' | 'pilot') => { const s = structuredClone(view()); s.flight!.values!.departureTime.source = source; return Object.entries(list(now(s), 'dis.dep')).map((r) => r.join(': ')); };
  for (const [source, before, after] of [['soonest', 'Off blocks: company time', '11:00Z, company time'], ['booking', 'Read from: Your booking in vAMSYS', '11:00Z, your booking in vAMSYS'], ['pilot', 'Read from: Your choice on Fly', '11:00Z, your choice on Fly']] as const)
    assert.deepEqual([says(() => dispatchViews.book()[0], source).includes(before), says(() => dispatchViews.fill()[0], source).includes(`Before the plan: ${after}`)], [true, true], source);
  // Before the plan it is the flight's own, without the tag.
  const own = now(dispatchViews.book()[0]).values.find((v) => v.wire === 'dis.dep')!;
  assert.deepEqual([own.figure, own.tag], ['11:00', undefined]);
  const guess = structuredClone(dispatchViews.book()[0]);
  guess.flight!.values!.departureTime.source = 'soonest';
  assert.equal(now(guess).values.find((v) => v.wire === 'dis.dep')!.figure, 'about 11:00');
});

test('F19: each value of Dispatch says whose it is, and the network what becomes of the plan', () => {
  const s = dispatchViews.book()[0], d = now(s);
  for (const wire of ['dis.dep', 'dis.type', 'dis.net']) assert.deepEqual([list(d, wire)['Read from'], list(d, wire)['How it is used']], ['Your choice on Fly', undefined], wire);
  for (const [source, says] of [['sim', 'The sim'], ['booking', 'Your booking in vAMSYS'], ['plan', 'The plan from SimBrief'], [null, undefined]] as const) {
    const other = structuredClone(s);
    other.flight!.values!.aircraftType.source = source;
    assert.equal(list(now(other), 'dis.type')['Read from'], says, `${source}`);
  }
  assert.equal(list(d, 'dis.net')['Flight plan'], 'The plan will be filed');
  assert.equal(list(now(load('plan-make')), 'dis.net')['Flight plan'], 'Nothing is filed');
  const at = (state: 'seen' | 'skipped') => { const x = dispatchViews.fill()[0]; x.flight!.network!.filing.state = state; return list(now(x), 'dis.net')['Flight plan']; };
  assert.deepEqual([at('seen'), at('skipped')], ['Filed', 'Nothing is filed']);
  assert.deepEqual([stop(d, 'book').From, stop(d, 'book').To], ['XEXA, where your airline has you', 'XEXB, from the flight you chose']);
  // The question says the pilot is elsewhere.
  const seat = stop(now(asks('vamsys-jumpseat')), 'book');
  assert.deepEqual([seat.From, seat.To], [undefined, `${asks('vamsys-jumpseat').flight!.start!.to}, from the flight you chose`]);
});

test('F20: the stop that comes next says what happens there, and no other does', () => {
  const next = (s: Snapshot) => { const d = now(s); return Object.keys(d.stops).flatMap((id) => (stop(d, id).Next ? [`${id}: ${stop(d, id).Next}`] : [])); };
  assert.deepEqual(next(dispatchViews.book()[0]), ['plan: The plan.']);
  assert.deepEqual(next(load('vamsys-window-booked')), ["file: Filing on VATSIM, with the plan's level and route."]);
  assert.deepEqual(next(dispatchViews.plan()[0]), ['start: Your apps start.']);
  assert.deepEqual(next(dispatchViews.fill()[0]), ['start: Your apps start.']);
  assert.deepEqual(next(load('starting-ask')), ['connect: Connecting to VATSIM as XAMPLE1.']);
  assert.deepEqual(next(dispatchViews.place()[0]), ['off: The flight opens, at the stand.']);
  const unread = load('vamsys-window-booked');
  Object.assign(unread.flight!, { plan: null, planRead: { state: 'failed', message: 'No plan.' } });
  assert.deepEqual(next(unread), ['file: Nothing until the plan is read.']);
});

test('Step away is not there before it can be pressed; in cruise it is the button of the page and not in the menu', () => {
  const away = (s: Snapshot) => { const m = now(s); return [m.buttons.quiet?.press === 'away.leave', m.ways.menu.some((w) => w.press === 'away.leave')]; };
  const stand = load('vatsim-connected'), online = (s: Snapshot) => { s.flight!.network!.state = 'online'; return s; };
  assert.deepEqual(away(online(stand)), [false, false]);
  assert.deepEqual(away(online(load('vatsim-climb'))), [false, false]);
  const cruise = stations(load('vatsim-cruise'));
  cruise.flight!.canStepAway = true;
  assert.deepEqual(away(cruise), [true, false]);
  assert.deepEqual(away(online(load('vatsim-descent'))), [false, false], 'too late for it');
  assert.deepEqual(away(load('plan-loading')), [false, false], 'offline');
  // With a fault of wayPoint beside it the button is in one of the questions.
  const [asked] = stageViews.missing.unsaved();
  Object.assign(asked.flight!, { canStepAway: true, offSince: asked.now });
  assert.ok(now(asked).step!.questions!.some((q) => q.quiet?.press === 'away.leave'));
  assert.deepEqual(away(asked), [false, false], 'among the questions');
});

test('F12: the countdown to off blocks says that it is no slot, while the tips are shown', () => {
  const said = (s: Snapshot) => now(s).values.find((v) => v.wire === 'std.off')!.more.rows.some((r) => /not a slot: nothing happens by itself at zero\.$/.test(r.text)), s = load('plan-loading');
  assert.equal(said(s), true);
  s.look = { panelOpacity: 100, showTips: false, reduceMotion: false };
  assert.equal(said(s), false);
});

test('B2: a plan that is not there yet is said first, and why it is not, once: without the browser runtime and in the pilot\'s own browser', () => {
  const pressed = 'wayPoint does not generate it again.';
  for (const view of ['planNotThere', 'planNotThereOwn'] as const) {
    const [s] = dispatchViews[view](), d = now(s);
    assert.equal(d.sentence!.text, "The new plan isn't there yet.", view);
    assert.match(d.sentence!.second!, /^SimBrief still has the one made 08:00Z\. .*Generate it there( only if it is missing)?\./, view);
    // B2-R1: that wayPoint does not press again stands there, and the button reads.
    assert.equal(d.sentence!.second!.includes(pressed), view === 'planNotThere');
    assert.deepEqual([d.buttons.filled!.press, d.buttons.filled!.label], ['dis.read', "I've generated it"], view);
    assert.doesNotMatch(JSON.stringify(d.step), /Generate in your browser|Make the plan"/, view);

    // No answer: the reason is part of the core's line, and is not said before it too.
    Object.assign(s.flight!, { plan: null, planRead: { state: 'failed', message: 'No answer from SimBrief.' } });
    Object.assign(current(s), { title: "The plan was not read", line: `No answer from SimBrief. ${pressed} Generate it only if it is missing.` });
    const f = now(s), all = `${f.sentence!.text} ${f.sentence!.second}`;
    assert.deepEqual([f.sentence!.text, f.sentence!.tone], ["The plan was not read.", 'failed'], view);
    assert.equal(all.split('No answer from SimBrief').length, 2, all);
    assert.ok(all.includes(pressed));
    // A line of its own, without the reason, does not hide it.
    Object.assign(current(s), { line: 'The form is not filled in yet.' });
    assert.equal(now(s).sentence!.text, 'No answer from SimBrief.', view);
  }
  // In wayPoint's own window the line says how that stands.
  const closed = asks('plan-window-working', { window: 'stopped', stalled: true, title: 'Generate the plan', line: "SimBrief's page is closed.", activity: { at: 'closed', since: '2026-01-10T10:00:00+00:00' } });
  assert.equal(now(closed).sentence!.text, "SimBrief's page is closed.");
});

test('a booking the pilot has already: "I\'ve booked it" is the first link beside the main button, and a plan the sentence asks for is the main one', () => {
  const beside = (s: Snapshot) => { const { buttons: { filled, quiet }, step } = now(s); return [filled?.press, inOrder(step!.ways).on.find((w) => ['dis.read', 'dis.notBooked'].includes(w.press))?.press ?? null, quiet !== null]; };
  const line = "Is it your booking's?", offers = { requestId: 'example-2', from: 'XEXA', to: 'XEXB', madeAt: '2026-01-10T07:50:00+00:00' };
  for (const at of ['yours', 'closed', 'limited', 'bookingOpen', 'signedOut', 'pageChanged']) {
    const s = dispatchViews.bookYours()[0];
    current(s).activity!.at = at;
    assert.deepEqual(beside(s), ['dis.open', 'dis.read', false], at);
    assert.equal(now(s).step!.ways.find((w) => w.press === 'dis.read')!.label, "I've booked it", at);
    // The sentence says nothing of a plan: it waits with the other ways.
    current(s).offers = offers;
    assert.deepEqual([...beside(s), now(s).step!.ways.some((w) => w.press === 'dis.usePlan')], ['dis.open', 'dis.read', false, true], at);
    current(s).line = line;
    assert.deepEqual([...beside(s), now(s).step!.ways.some((w) => w.press === 'dis.usePlan')], ['dis.usePlan', 'dis.read', false, false], at);
    // Words for a plan that is gone bring no button.
    delete current(s).offers;
    assert.deepEqual(beside(s), ['dis.open', 'dis.read', false], at);
  }
  const offered = now(dispatchViews.planOffered()[0]);
  assert.equal(offered.sentence!.text, 'SimBrief has an older plan.');
  const [asked] = dispatchViews.planOffered();
  current(asked).title = "Is this your booking's plan?";
  assert.equal(now(asked).sentence!.text, "Is this your booking's plan?");
  assert.match(offered.sentence!.second!, /before you stopped Dispatch at 08:01Z\. Is it your booking's\?/);
  assert.deepEqual([offered.buttons.filled!.press, offered.step!.ways.map((w) => w.press), offered.buttons.filled!.args], ['dis.usePlan', ['dis.read', 'dis.open', 'dis.skip'], { flight: 'example', requestId: 'example-2' }]);
  const own = asks('plan-make', { offers, line, stalled: true, title: 'SimBrief has an older plan' });
  assert.deepEqual([...beside(own), now(own).step!.ways.find((w) => w.press === 'dis.read')!.label], ['dis.usePlan', 'dis.read', false, "I've generated it"]);
  // Said already: then it reads the plan again. At work, or a press nobody can tell the end of.
  assert.deepEqual([beside(dispatchViews.bookedSaid()[0]), beside(dispatchViews.book()[0]), beside(dispatchViews.looked()[0])], [['dis.open', 'dis.read', false], [undefined, null, false], ['dis.retry', 'dis.read', false]]);
  assert.deepEqual(now(dispatchViews.looked()[0]).step!.ways.map((w) => w.press).slice(0, 2), ['dis.read', 'dis.notBooked']);
});

test('a booking the pilot made, with the plan not there yet: that is said, and nothing on the page tells how to book', () => {
  for (const at of ['yours', 'closed', 'noRuntime', 'limited']) {
    const [s] = dispatchViews.bookedNotThere();
    current(s).activity!.at = at;
    const d = now(s);
    assert.equal(d.sentence!.text, "The new plan isn't there yet.", at);
    assert.match(d.sentence!.second!, /^SimBrief still has the one made 08:00Z\. Generate it there if it is missing\./, at);
    assert.equal(d.buttons.filled!.press, 'dis.read', at);
    assert.doesNotMatch(JSON.stringify([d.sentence, d.step]), /Create Booking|Book it/, at);
  }
  // Without that word the line says how the window stands.
  for (const at of ['yours', 'closed', 'noRuntime', 'limited']) {
    const s = asks('vamsys-window-working', { window: 'stopped', stalled: true, title: 'Book XEXA to XEXB in vAMSYS', line: 'The site was opened too often.', activity: { at, since: '2026-01-10T10:00:00+00:00' } });
    assert.equal(now(s).sentence!.text, 'The site was opened too often.', at);
  }
  // Of the presses that open the airline's page only "Book it for me" says that it books, and it is the one filled button.
  const all = (view: 'bookedSaid' | 'bookedNone' | 'bookedNotThere') => { const d = now(dispatchViews[view]()[0]), filled = d.buttons.filled; return { filled, open: [filled, ...d.step!.ways].filter((p) => p?.press === 'dis.open') }; };
  assert.deepEqual(all('bookedNone').open.map((p) => [p!.label, p!.args]), [['Book it for me', { flight: 'example', book: true }]]);
  assert.equal(all('bookedNone').filled!.press, 'dis.open');
  assert.deepEqual(all('bookedSaid').open.map((p) => [p!.label, p!.args]), [['Look at vAMSYS', { flight: 'example' }]]);
  assert.deepEqual(all('bookedNotThere').open.map((p) => [p!.label, p!.args]), [['Open vAMSYS', { flight: 'example' }]]);
  // With an open press the core's words are of that press.
  const [s] = dispatchViews.looked();
  current(s).stalled = true;
  assert.match(now(s).sentence!.text, /^vAMSYS shows no booking yet, so wayPoint books nothing\./);
});
