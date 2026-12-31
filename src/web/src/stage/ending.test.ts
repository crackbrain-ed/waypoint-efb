// The question at the end of a flight: its words for every reason, its answers, and that nothing else on the page hides it or says the same.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { debriefViews, ending, whole } from '../testing/debriefViews.ts';
import { load } from '../testing/snapshots.ts';
import { calling, elsewhere } from '../testing/stageViews.ts';
import type { EndQuestion, EndWhy, Snapshot } from '../state.ts';
import { activities as maps } from '../wire/activities.ts';
import { debriefTop, type Asked, type DebriefTop } from './debrief/debrief.ts';
import { moreOf } from './dialogs.ts';
import { endNote } from './ending.ts';
import { stageModel, type StageDrawing } from './model.ts';
import { inOrder } from './stepNote.ts';

const HOLDS = 'Until you answer, nothing is sent, closed or disconnected.';
const drawn = (s: Snapshot, lost = false): StageDrawing => { const m = stageModel(s, { lost, acts: maps }); assert.ok(m.built); return m; };
const over = (more: Partial<EndQuestion> = {}, change: (s: Snapshot) => void = () => {}): Snapshot => { const s = debriefViews['your turn']().told; ending(more)(s); change(s); return s; };
const top = (s: Snapshot, more: Partial<Asked> = {}): DebriefTop => debriefTop(s, whole(), true, { lost: false, asked: false, sent: false, unread: null, maps, ...more })!;
const names = (all: readonly ({ label: string } | null | undefined)[]) => all.flatMap((b) => (b ? [b.label] : []));

test('each reason is one sentence of its own before the question, the drawn one where it landed elsewhere', () => {
  const said = (more: Partial<EndQuestion>) => endNote(elsewhere(more), false)!.sentence;
  const all: Record<EndWhy, string> = {
    returned: 'You turned back to XEXA.', diverted: 'You landed at XEXC, not at XEXB.', awayFromAirport: 'You landed away from any airport.', landingUnseen: "wayPoint didn't see the landing.", trackedBefore: 'Pegasus tracked before Dispatch.',
    slewedDown: 'Slew was on at the touchdown.', slewed: 'Slew was on after the take-off.', leftElsewhere: 'You left from another airport than planned.', landedElsewhereFirst: 'You landed elsewhere first.', interrupted: 'The flight was interrupted in MSFS.',
    froze: 'MSFS sent nothing for a while.', trackedLate: 'Pegasus started tracking after off blocks.', trackerGone: 'Pegasus was not running for a while.', placeNotKnown: "wayPoint doesn't know if you landed at XEXB.",
  };
  for (const [why, text] of Object.entries(all)) assert.deepEqual(said({ why: why as EndWhy, landed: why === 'returned' ? 'XEXA' : 'XEXC' }), { tone: 'turn', tag: 'Your turn', icon: 'hand', text: `${text} Send the report?`, second: HOLDS }, why);
  assert.deepEqual(['returned', 'diverted'].map((why) => said({ why: why as EndWhy, landed: undefined }).text), ['You turned back. Send the report?', 'You did not land at XEXB. Send the report?']);
  assert.deepEqual([said({ asksReport: false }).text, said({ asksReport: false }).second], ['You landed at XEXC, not at XEXB. End this flight?', 'Until you answer, nothing is closed or disconnected.']);
});

test('the answers stand beside each other on both pages, and nothing ends the flight a second way', () => {
  const s = elsewhere(), d = drawn(s), t = top(over());
  assert.deepEqual(names(d.step!.answers!), ['Send it in Pegasus', 'No report']);
  assert.deepEqual([names(d.step!.ways), names(Object.values(d.buttons))], [['Later'], ['Disconnect vPilot now']]);
  assert.deepEqual([names(t.ending!.answers), names(t.ending!.ways), names(Object.values(t.buttons))], [['Send it in Pegasus', 'No report'], ['Later'], ['Disconnect vPilot now']]);
  assert.deepEqual([t.open, t.steps, t.asking, t.questions], [[], null, false, null]);
  assert.deepEqual(d.values.map((v) => v.label), ['Landing', 'Air time', 'Block time', 'Report']);
  assert.deepEqual([d, t].map((x) => x.values.at(-1)!.figure), ['Not sent', 'Not sent']);
  assert.equal(moreOf(s, false).ending, null);
  assert.deepEqual(names(drawn(elsewhere({ asksReport: false })).step!.answers!), ['End this flight']);
  assert.deepEqual(names(Object.values(drawn(elsewhere({ canDisconnect: false })).buttons)), []);
});

test('risk 1: the question stands in full beside each other sentence of the page', () => {
  const stands = (d: StageDrawing) => (d.step!.questions ?? [{ sentence: d.sentence! }]).map((q) => q.sentence.text);
  const parked: Record<string, (s: Snapshot) => void> = {
    'not saved': (s) => { s.recorder = { ...s.recorder, state: 'failed' }; }, paused: (s) => { s.sim.state = 'paused'; }, 'sim gone': (s) => { s.sim.state = 'off'; }, 'a call': (s) => { calling(s); },
    'off the network': (s) => { s.flight!.offSince = s.now; }, 'an ask': (s) => { s.flight!.asks = load('vatsim-connect').flight!.asks; }, silent: (s) => { s.sim.state = 'noData'; },
  };
  for (const [name, change] of Object.entries(parked)) {
    const s = elsewhere();
    change(s);
    const d = drawn(s), said = stands(d);
    assert.ok(said.includes('You landed at XEXC, not at XEXB. Send the report?'), `${name}: ${said}`);
    assert.deepEqual(names([...(d.step!.answers ?? []), ...(d.step!.questions ?? []).flatMap((q) => q.answers ?? [])]), ['Send it in Pegasus', 'No report'], name);
    assert.equal([d.buttons.filled, ...(d.step!.questions ?? []).map((q) => q.filled)].filter((b) => b?.press.startsWith('end.')).length, 0, name);
  }
  const ended: Record<string, [(s: Snapshot) => void, Partial<Asked>]> = {
    'not saved': [(s) => { s.recorder = { ...s.recorder, state: 'failed' }; }, {}], unread: [() => {}, { unread: 'No answer.' }], 'after a restart': [(s) => { s.flight!.report!.afterRestart = true; }, {}],
    asked: [() => {}, { asked: true }], 'the pilot sent it': [(s) => { s.flight!.report!.canSend = true; }, { sent: true }],
  };
  for (const [name, [change, more]] of Object.entries(ended)) {
    const s = over({}, change), t = debriefTop(s, more.unread ? null : whole(), true, { lost: false, asked: false, sent: false, unread: null, maps, ...more })!;
    assert.deepEqual([t.sentence!.text, t.sentence!.second], ['Pegasus started tracking after off blocks. Send the report?', HOLDS], name);
    assert.ok(!(t.questions ?? []).some((q) => q.presses.some((b) => /report|sent/i.test(b.label))), name);
  }
  assert.equal(top(over({}, ended['not saved'][0])).questions!.length, 1);
});

test('after "Send it" it waits for the report, and one that may be out is looked at first', () => {
  const waits = { sendItAt: '2026-01-10T10:50:00Z', canDisconnect: false }, t = top(over(waits));
  assert.deepEqual([t.sentence!.text, t.sentence!.second, t.sentence!.tag], ['Waiting for your Submit in Pegasus.', undefined, 'Your turn']);
  assert.deepEqual([names(Object.values(t.buttons)), names(t.ending!.ways), t.ending!.answers], [['Open Pegasus'], ["It's sent", 'No report'], []]);
  const maybe = (s: Snapshot) => { s.flight!.report!.mayBeSent = true; }, look = 'Your report may already be sent. Look in Pegasus before you press anything.';
  assert.equal(top(over(waits, maybe)).sentence!.text, look);
  assert.equal(top(over({}, maybe)).sentence!.second, `${look} ${HOLDS}`);
});

test('"Later" folds it to one line that keeps its answers', () => {
  const d = drawn(elsewhere({ later: true })), t = top(over({ later: true }));
  assert.deepEqual([d.sentence, t.sentence!.text], [{ tone: 'plain', icon: 'clock', text: 'The report waits for your answer.' }, 'The report waits for your answer.']);
  assert.deepEqual([names(d.step!.ways), names(t.ending!.ways)], [['Send it in Pegasus', 'No report', 'Disconnect vPilot now'], ['Send it in Pegasus', 'No report', 'Disconnect vPilot now', 'Fly on from here']]);
  const order = Object.values(inOrder(t.ending!.ways)).flat();
  assert.deepEqual([names(order).slice(0, 2), names([...Object.values(d.buttons), ...Object.values(t.buttons)])], [['Send it in Pegasus', 'No report'], []], 'the answers stand together, straight under their sentence');
  assert.equal(drawn(elsewhere(), true).step, undefined, 'without the core nothing can be answered');
});

test('a disconnect that did not come is said under the question, the wait and the folded line, on both pages', () => {
  const disconnectSaid = 'vPilot did not disconnect. Disconnect there.', second = (more: Partial<EndQuestion>) => [drawn(elsewhere(more)), top(over(more))].map((x) => x.sentence!.second);
  assert.deepEqual(second({ disconnectSaid }), Array(2).fill(`${HOLDS} ${disconnectSaid}`));
  assert.deepEqual(second({ disconnectSaid, sendItAt: '2026-01-10T10:50:00Z' }), Array(2).fill(disconnectSaid));
  assert.deepEqual(second({ disconnectSaid, later: true }), Array(2).fill(disconnectSaid));
});
