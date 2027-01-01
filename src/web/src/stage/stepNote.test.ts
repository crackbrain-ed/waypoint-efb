// A step state in its two lines and with its presses, over every row of the core's own table.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { ASK } from '../oldNames.ts';
import type { StepId } from '../state.ts';
import { dispatchViews } from '../testing/dispatchViews.ts';
import { rowIn, stepIn, stepTable, toldFor, type TableRow } from '../testing/steps.ts';
import { toolOfAsk } from '../tools.ts';
import { activities } from '../wire/activities.ts';
import { formatTime } from '../wire/format.ts';
import { presses } from '../wire/presses/index.ts';
import type { Activities } from './activity.ts';
import type { AskPress } from './asks.ts';
import { stageModel, type StageDrawing } from './model.ts';
import { inOrder, kindOf, noteOf, noteOuts, outPress, stepOfAsk, TURN, type OutCase } from './stepNote.ts';

const since = '2026-01-10T10:02:00+00:00', now = '2026-01-10T10:03:00+00:00', scenario = 'vamsysVatsim';
const its = (r: TableRow) => ({ ...stepIn(r, since), ...(r.step === 'program' && { program: toolOfAsk(ASK.startTracker, scenario)! }) });
/** All that a press can need is there, so what is missing is the press itself. */
const at: OutCase = { flight: 'example', lost: false, scenario, round: 1, rest: true, press: 'example' };
/** A capital, or a name as its owner writes it: wayPoint, vAMSYS. */
const BEGINS = /^(?:[A-Z]|[a-z]+[A-Z])/;
const page = { lost: false, acts: activities as Activities };
const drawn = (s: Parameters<typeof stageModel>[0], lost = false): StageDrawing => { const m = stageModel(s, { ...page, lost }); assert.ok(m.built); return m; };

test('every row of the table is drawn: a kind, two lines without a gap, one filled button at most and the ways out in their order', () => {
  const kinds = new Set<string>();
  for (const r of stepTable) for (const mine of [true, false]) {
    const st = its(r), kind = kindOf(st), note = noteOf(st, { now, lost: false, mine }), of = `${r.step} ${r.word}`;
    kinds.add(kind);
    assert.equal(note === null, ['done', 'doneByHand'].includes(r.state), of);
    if (!note) continue;
    for (const line of [note.text, note.second]) if (line !== undefined) assert.ok(BEGINS.test(line) && line.endsWith('.') && !line.startsWith('VAMSYS') && !/[{}]|undefined|null|  /.test(line), `${of}: ${line}`);
    assert.notEqual(note.text, note.second, of);
    // What needs the pilot says so, and gives a cause or something to do. What failed is red, whatever is asked.
    if (['needs', 'failed'].includes(kind)) assert.ok(note.tag === TURN || (note.tone === 'failed' && note.second), of);
    else assert.ok(note.tag === undefined && note.state, of);
    const { filled, outs } = noteOuts(st, at), all = [filled, ...outs.on, ...outs.without, ...outs.stop].filter((p) => p !== null);
    assert.ok(!filled || ['needs', 'failed'].includes(kind), `${of}: a filled button where nothing is asked`);
    assert.equal(new Set(all.map((p) => `${p.press} ${p.label}`)).size, all.length, `${of}: a press twice`);
    assert.deepEqual(inOrder([...outs.stop, ...outs.without, ...outs.on]), outs, of);
  }
  assert.deepEqual([...kinds].sort(), ['again', 'failed', 'needs', 'over', 'skipped', 'waits']);
});

/** The outs of the core that have no press there, by their own word, with the steps or the states they are missing in. Whoever builds a press takes it out here. */
const NO_PRESS: Record<string, string[]> = {
  startAppsNow: ['simReady'], keepWaiting: ['simReady', 'recording'], crashed: ['recording'], connected: ['connect'], sendAsItIs: ['endQuestion'], noReport: ['endQuestion'], later: ['endQuestion'], doIt: ['disconnect', 'closePrograms'],
  lookAgain: ['trackerRefresh', 'trackerStart', 'trackerComplete', 'report'], notThere: ['file', 'trackerRefresh', 'trackerStart'],
  // Only the network's own data says that it is filed.
  didItMyself: ['file'],
  startWithout: ['appsHeld.booking', 'appsHeld.plan', 'appsHeld.filing'], notThisTime: ['appsHeld', 'program.waiting', 'program.withSim', 'program.waitsForSim'],
  startNow: ['program.waiting', 'program.withSim', 'program.waitsForSim'], startedIt: ['program.waiting', 'program.withSim', 'program.waitsForSim'],
  connectNow: ['connect.notBegun', 'connect.stopped', 'connect.noAnswer', 'connect.noEvent', 'connect.noFeed', 'connect.notRecorded', 'connect.alreadyConnected', 'connect.connected', 'connect.simNotReady', 'connect.cutBySim', 'connect.cutByFiling', 'connect.cutByScreen', 'connect.disconnected'],
  leaveIt: ['closePrograms.leftOpen', 'closePrograms.left', 'closePrograms.flightCantTell'],
};

test('risk 1: every way out of the table has a press of the map, or stands in the list of those that have none', () => {
  const none: Record<string, string[]> = {};
  for (const step of new Set(stepTable.map((r) => r.step))) for (const out of new Set(stepTable.filter((r) => r.step === step).flatMap((r) => r.outs))) {
    const rows = stepTable.filter((r) => r.step === step && r.outs.includes(out)), without = rows.filter((r) => { const p = outPress(out, its(r), at); assert.ok(!p || p.press in presses, `${step} ${r.word}: ${p?.press}`); return !p; });
    if (without.length) (none[out] ??= []).push(...(without.length === rows.length ? [step] : without.map((r) => `${step}.${r.word}`)));
  }
  assert.deepEqual(none, NO_PRESS);
});

/** A scene of each step that has an ask, and that ask. */
const scenesOf: Partial<Record<StepId, keyof typeof dispatchViews>> = { book: 'bookYours', plan: 'planNotThere', file: 'failed', connect: 'conn', trackerRefresh: 'refresh', trackerStart: 'startThere' };
const inState = (r: TableRow, takes: boolean) => {
  const [s] = dispatchViews[scenesOf[r.step]!](), ask = s.flight!.asks!.find((a) => a.state === 'current')!, filing = s.flight!.network?.filing;
  Object.assign(ask, { canRetry: takes, window: 'stopped' });
  delete ask.countdown;
  delete ask.activity;
  delete ask.mayBeFiled;
  if (takes) ask.openPress = { of: 'flight', button: 'Example', at: '2026-01-10T10:00:00+00:00', mayEnd: true }; else delete ask.openPress;
  if (r.why === 'callsignTaken' && takes) ask.anyway = true; else delete ask.anyway;
  if (filing) Object.assign(filing, { canOpen: takes, reading: false });
  s.steps = [{ ...stepIn(r, since) }];
  const m = drawn(s), presses = [m.buttons.filled, m.buttons.quiet, ...(m.step?.ways ?? [])].filter((p) => !!p);
  return { s, m, presses: presses as AskPress[] };
};

test('a step has the ways out its table gives it, each once, and none the core refuses now', () => {
  let seen = 0;
  for (const r of stepTable.filter((x) => scenesOf[x.step] && !['done', 'doneByHand', 'skipped'].includes(x.state))) for (const takes of [true, false]) {
    const { s, presses } = inState(r, takes), of = `${r.step} ${r.word}`, { filled, outs } = noteOuts(stepIn(r, since), { ...at, flight: s.flight!.id }), its = new Set(presses.map((p) => p.press));
    assert.equal(new Set(presses.map((p) => p.press + JSON.stringify(p.args))).size, presses.length, `${of}: ${presses.map((p) => p.label)}`);
    if (takes) for (const p of [filled, ...outs.on, ...outs.without]) { if (p) { seen++; assert.ok(its.has(p.press), `${of} has no ${p.label}`); } }
    else for (const press of ['dis.retry', 'dis.connectAgain', 'dis.notBooked', 'dis.connectAnyway']) assert.ok(!its.has(press), `${of}: ${press} is refused`);
    if (!takes) assert.ok(!presses.some((p) => p.label === 'File it myself'), of);
  }
  assert.ok(seen > 100, String(seen));
});

test('a tracker that does not run is started, left to the pilot or gone on without, and nothing else is offered', () => {
  for (const step of ['trackerRefresh', 'trackerStart'] as const) for (const takes of [true, false]) {
    const { m, presses } = inState(rowIn(step, 'notRunning'), takes);
    assert.deepEqual(presses.map((p) => [p.press, p.label]), [['fly.openTracker', 'Start it now'], ['deb.leave', 'Start the flight myself'], ['dis.skip', 'Go on without Pegasus']], step);
    assert.equal(m.buttons.filled?.press, 'fly.openTracker');
    assert.equal(presses[1].args?.round, 0, 'no countdown runs');
    assert.match(m.sentence!.second!, /Without Pegasus, no report will be sent\.$/);
  }
});

test('what waits for the world has no filled button, and without the core no press of a step goes out', () => {
  for (const word of ['stillConnected', 'limited']) {
    const { m, s } = inState(rowIn('file', word), true);
    Object.assign(s.flight!.asks!.find((a) => a.state === 'current')!, { window: 'waiting', open: 'Example' });
    assert.equal(drawn(s).buttons.filled, null, word);
    assert.ok(m.step!.ways.length > 1, word);
  }
  for (const view of ['file', 'failed', 'looked', 'refresh', 'taken', 'three', 'counts'] as const) {
    const [s] = dispatchViews[view](), all = (lost: boolean) => { const { buttons, step } = drawn(s, lost), asks = step!.questions ?? [{ ...buttons, ways: step!.ways }]; return asks.flatMap((q) => [q.filled, q.quiet, ...q.ways]).filter((p) => !!p); };
    assert.ok(all(false).length > 0 && all(false).every((p) => !p.disabled), view);
    assert.deepEqual(all(true).filter((p) => !p.disabled).map((p) => p.label), [], view);
  }
});

test('a sign-in that is tried again has every way on beside it, and asks nothing', () => {
  const { m, s } = inState(rowIn('file', 'signInExpired'), true);
  assert.deepEqual([m.buttons.filled, m.step!.ways.map((w) => w.label)], [null, ['Sign in to VATSIM', 'File it myself', 'Skip filing']]);
  delete s.flight!.asks!.find((a) => a.state === 'current')!.window;
  assert.equal(drawn(s).buttons.filled, null);
});

test('once the aircraft moves the filing is not looked at again: the core takes no such press then', () => {
  const { s, presses } = inState(rowIn('file', 'pageChanged'), true);
  assert.equal(presses.find((p) => p.press === 'dis.filingRead')?.label, 'Look for my plan');
  s.flight!.active = true;
  assert.ok(!JSON.stringify(drawn(s)).includes('dis.filingRead'));
});

test('"File it myself" asks once more only where wayPoint would still file by itself', () => {
  const myself = (word: string) => { const { presses } = inState(rowIn('file', word), true); return !!presses.find((p) => p.label === 'File it myself')!.again; };
  assert.deepEqual(['signedOut', 'robotCheck', 'unread', 'signInExpired', 'pageChanged', 'closed'].map(myself), [true, true, true, true, false, false]);
});

test('of two steps under one ask the one that is not left out speaks', () => {
  const report = stepIn(rowIn('report', 'waiting'), since), left = stepIn(rowIn('trackerComplete', 'leftOut'), since);
  assert.equal(stepOfAsk({ ...dispatchViews.file()[0], steps: [left, report] }, ASK.complete, false)?.step, 'report');
});

test('the core and the map of what wayPoint does call the same states failed', () => {
  for (const [step, id] of [['book', 'act.book'], ['plan', 'act.plan'], ['file', 'act.file'], ['connect', 'act.connect']] as const) {
    const { failed, yours } = activities[id] as { failed: readonly string[]; yours: readonly string[] };
    for (const r of stepTable.filter((x) => x.step === step)) {
      if (yours.includes(r.word)) assert.notEqual(kindOf(its(r)), 'failed', `${step} ${r.word}`);
      // Some pass by themselves: wayPoint tries again, or waits for the network's data.
      if (failed.includes(r.word)) assert.ok(['failed', 'needs', 'again'].includes(kindOf(its(r))) || r.on === 'feed', `${step} ${r.word}`);
    }
  }
});

test('risk 2: without the core a step says when it was read, wherever it stands, and never that it goes on', () => {
  for (const r of stepTable) {
    const note = noteOf(its(r), { now, lost: true, mine: true });
    if (note) assert.ok(note.second!.endsWith(`Read ${formatTime(now)}.`), `${r.step} ${r.word}`);
  }
  for (const name of ['file', 'fill', 'failed', 'wait', 'notPressed', 'three'] as const) {
    const [s] = dispatchViews[name](), m = drawn(s, true), said = m.step?.questions?.map((q) => q.sentence) ?? [m.sentence!], read = `Read ${formatTime(s.now)}.`;
    assert.ok(said.some((x) => x.second?.endsWith(read)), `${name}: ${JSON.stringify(said)}`);
    assert.ok(!JSON.stringify(drawn(s)).includes(read), name);
  }
});

test('it tries again: when, and the how manieth of how many', () => {
  const r = stepTable.find((x) => x.state === 'tryingAgain' && x.tries)!, st = { ...its(r), nextTry: '2026-01-10T10:05:00+00:00', try: 2, tries: 3 };
  assert.match(noteOf(st, { now, lost: false, mine: true })!.text, /wayPoint tries again at 10:05Z, try 2 of 3\.$/);
  assert.equal(noteOf(st, { now, lost: false, mine: true })!.tag, undefined, 'it asks nothing');
});

test('what waits says since when; what wayPoint does after the pilot is said only where it does it', () => {
  const waits = its(stepTable.find((x) => x.state === 'waiting' && x.limit)!), signIn = its(rowIn('file', 'signInExpiredAgain'));
  assert.match(noteOf(waits, { now, lost: false, mine: false })!.second!, /Since 10:02Z\. wayPoint waits until /);
  assert.match(noteOf(signIn, { now, lost: false, mine: true })!.second!, /After it, wayPoint files the plan by itself\.$/);
  assert.doesNotMatch(noteOf(signIn, { now, lost: false, mine: false })!.second!, /wayPoint/);
  const cut = (word: string) => noteOf(its(rowIn('connect', word)), { now, lost: false, mine: true })!.text;
  assert.deepEqual([cut('cutByFiling'), cut('cutByScreen')], ['Waiting for your plan to be filed.', 'Open wayPoint, or connect in vPilot yourself.']);
});

test('a step wayPoint does by itself and has not begun yet is no question, and becomes one when it does not begin', () => {
  const view = (seconds: number, byItself: boolean, lost = false) => {
    const [s] = dispatchViews.file(), ask = s.flight!.asks!.find((a) => a.state === 'current')!;
    for (const k of ['window', 'activity', 'open', 'stalled', 'anyway'] as const) delete ask[k];
    s.setup!.fileForMe = byItself;
    toldFor(s, ask, 'notBegun', new Date(Date.parse(s.now) - seconds * 1000).toISOString());
    return drawn(s, lost);
  };
  const soon = view(2, true);
  assert.deepEqual([soon.buttons.filled, soon.sentence!.tag, soon.sentence!.tone], [null, undefined, 'working']);
  assert.equal(soon.sentence!.second, 'wayPoint does it by itself. It has not begun yet.');
  assert.match(view(2, true, true).step!.questions!.find((q) => q.key === 'submitFiling')!.sentence.second!, /It has not begun yet\. Read \d\d:\d\dZ\.$/);
  for (const asked of [view(90, true), view(2, false)]) assert.deepEqual([asked.sentence!.tag, !!asked.buttons.filled], [TURN, true]);
});

const stepIds: Record<StepId, true> = { look: true, book: true, plan: true, file: true, appsHeld: true, program: true, simReady: true, trackerRefresh: true, trackerStart: true, connect: true, recording: true, endQuestion: true, trackerComplete: true, report: true, disconnect: true, closePrograms: true };
test('the table has every step of the page', () => assert.deepEqual([...new Set(stepTable.map((r) => r.step))].sort(), Object.keys(stepIds).sort()));
