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
import { stageModel, type StageDrawing } from './model.ts';
import { inOrder, kindOf, noteOf, noteOuts, outPress, TURN, type OutCase } from './stepNote.ts';

const since = '2026-01-10T10:02:00+00:00', now = '2026-01-10T10:03:00+00:00', scenario = 'vamsysVatsim';
const its = (r: TableRow) => ({ ...stepIn(r, since), ...(r.step === 'program' && { program: toolOfAsk(ASK.startTracker, scenario)! }) });
/** All that a press can need is there, so what is missing is the press itself. */
const at: OutCase = { flight: 'example', lost: false, scenario, round: 1, rest: true, press: 'example' };
const page = { lost: false, acts: activities as Activities };
const drawn = (s: Parameters<typeof stageModel>[0], lost = false): StageDrawing => { const m = stageModel(s, { ...page, lost }); assert.ok(m.built); return m; };

test('every row of the table is drawn: a kind, two lines without a gap, one filled button at most and the ways out in their order', () => {
  const kinds = new Set<string>();
  for (const r of stepTable) for (const mine of [true, false]) {
    const st = its(r), kind = kindOf(st), note = noteOf(st, { now, lost: false, mine }), of = `${r.step} ${r.word}`;
    kinds.add(kind);
    assert.equal(note === null, ['done', 'doneByHand'].includes(r.state), of);
    if (!note) continue;
    for (const line of [note.text, note.second]) if (line !== undefined) assert.ok(/^[A-Zw].*\.$/.test(line) && !/[{}]|undefined|null|  /.test(line), `${of}: ${line}`);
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
  connectNow: ['connect.notBegun', 'connect.stopped', 'connect.noAnswer', 'connect.noEvent', 'connect.noFeed', 'connect.notRecorded', 'connect.alreadyConnected', 'connect.connected', 'connect.simNotReady', 'connect.countdownCut', 'connect.disconnected'],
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
});

test('a step wayPoint does by itself and has not begun yet is no question, and becomes one when it does not begin', () => {
  const view = (seconds: number, byItself: boolean) => {
    const [s] = dispatchViews.file(), ask = s.flight!.asks!.find((a) => a.state === 'current')!;
    for (const k of ['window', 'activity', 'open', 'stalled', 'anyway'] as const) delete ask[k];
    s.setup!.fileForMe = byItself;
    toldFor(s, ask, 'notBegun', new Date(Date.parse(s.now) - seconds * 1000).toISOString());
    return drawn(s);
  };
  const soon = view(2, true);
  assert.deepEqual([soon.buttons.filled, soon.sentence!.tag, soon.sentence!.tone], [null, undefined, 'working']);
  for (const asked of [view(90, true), view(2, false)]) assert.deepEqual([asked.sentence!.tag, !!asked.buttons.filled], [TURN, true]);
});

const stepIds: Record<StepId, true> = { book: true, plan: true, file: true, appsHeld: true, program: true, simReady: true, trackerRefresh: true, trackerStart: true, connect: true, recording: true, endQuestion: true, trackerComplete: true, report: true, disconnect: true, closePrograms: true };
test('the table has every step of the page', () => assert.deepEqual([...new Set(stepTable.map((r) => r.step))].sort(), Object.keys(stepIds).sort()));
