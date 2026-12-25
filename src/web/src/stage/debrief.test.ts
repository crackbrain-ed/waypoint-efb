import assert from 'node:assert/strict';
import { test } from 'node:test';
import { debriefViews, whole } from '../testing/debriefViews.ts';
import { load, loadDebrief, type Name } from '../testing/snapshots.ts';
import type { Debrief, PlanAsk, Snapshot } from '../state.ts';
import { activities as maps } from '../wire/activities.ts';
import { live } from '../wire/select.ts';
import { belowOf } from './debrief/below.ts';
import { debriefTop, type Asked } from './debrief/debrief.ts';
import type { LineStretch } from './linePlace.ts';

const quiet: Asked = { lost: false, asked: false, sent: false, unread: null, maps };
const top = (told: Snapshot | Name, more: Partial<Asked> = {}, d: Debrief | null = whole(), own = true, offline?: LineStretch[]) => debriefTop(typeof told === 'string' ? load(told) : told, d, own, { ...quiet, ...more }, offline)!;
const steps = (t: ReturnType<typeof top>) => t.steps?.steps.map((s) => `${s.name}: ${s.state}`) ?? null;
const presses = (t: ReturnType<typeof top>) => Object.values(t.buttons).filter((b) => b !== null).map((b) => b.press);
const value = (t: ReturnType<typeof top>, wire: string) => t.values.find((v) => v.wire === wire);
const asks = (s: Snapshot, id: PlanAsk['id']) => s.flight!.asks!.find((a) => a.id === id)!;
const with_ = (name: Name, change: (s: Snapshot) => void) => { const s = load(name); change(s); return s; };

test('risk 1: every state of the report has its own words and steps', () => {
  const said = (name: Name) => { const t = top(name); return [t.sentence?.tone, t.act, steps(t)]; };
  assert.deepEqual(said('pegasus-complete-countdown'), ['working', 'act.report', ['Complete the flight in Pegasus: work', 'Submit: toCome', 'Report sent: toCome']]);
  assert.deepEqual(said('pegasus-submit-countdown'), ['working', 'act.report', ['Complete the flight in Pegasus: done', 'Submit: work', 'Report sent: toCome']]);
  // Nothing says which of the two presses it is once the countdown is over, so the step names neither.
  assert.deepEqual(said('pegasus-complete-pressed'), ['working', 'act.report', ['Press in Pegasus: work', 'Report sent: toCome']]);
  assert.deepEqual(said('pegasus-send'), ['turn', 'act.report', ['Press in Pegasus: turn', 'Report sent: toCome']]);
  assert.deepEqual(said('pegasus-cant-tell'), ['caution', 'act.report', ['Press in Pegasus: stopped', 'Report sent: toCome']]);
  assert.equal(top('pegasus-cant-tell').sentence!.text, asks(load('pegasus-cant-tell'), 'completePegasus').line, 'why it stopped is the word of the core');
  assert.match(top('pegasus-submit-countdown').sentence!.text, /^Sending your report in Pegasus in \d+ s\.$/);
});

test('risk 1: "Report sent" is done, and "Sent by" said, only at the word of the core', () => {
  for (const state of ['current', 'waiting', 'seen', 'done', 'skipped'] as const) {
    const t = top(with_('pegasus-send', (s) => { Object.assign(asks(s, 'completePegasus'), { state, ...(state !== 'current' && state !== 'waiting' && { closedAt: s.now }) }); }));
    assert.equal(steps(t)?.includes('Report sent: done') ?? false, state === 'seen', state);
    assert.equal(value(t, 'deb.report')!.figure === 'Sent', state === 'seen', state);
  }
  const mine = top(with_('pegasus-send', (s) => { Object.assign(asks(s, 'completePegasus'), { state: 'done', closedAt: s.now }); }));
  assert.equal(value(mine, 'deb.report')!.figure, 'Marked as sent');
});

test('while the window of the ask is at work the step is at work, whatever the name of its state; at rest it is the pilot\'s', () => {
  const told = (change: (a: PlanAsk) => void) => steps(top(with_('pegasus-complete-pressed', (s) => change(asks(s, 'completePegasus')))))![0];
  for (const at of ['pressed', 'complete', 'aNewName']) assert.equal(told((a) => { a.window = 'working'; a.activity = { ...a.activity!, at } as PlanAsk['activity']; }), 'Press in Pegasus: work', at);
  assert.equal(told((a) => { a.window = undefined; a.activity = undefined; }), 'Complete the flight in Pegasus: turn');
});

test('risk 5: the press that stops a countdown stands there while it counts, with its round, and also while the question is asked', () => {
  for (const more of [{}, { asked: true }]) {
    const s = load('pegasus-submit-countdown'), t = top(s, more), leave = t.buttons.link!, count = live.trackerCountdown(s)!;
    assert.equal(leave.press, 'deb.leave');
    assert.deepEqual(leave.args, { flight: count.flightId, round: count.round });
    assert.equal(leave.disabled, false);
  }
  assert.match(top('pegasus-submit-countdown', { asked: true }).sentence!.second!, /is not sent yet\.$/, 'the question is not lost under the countdown');
  assert.ok(!presses(top('pegasus-send')).includes('deb.leave'));
  assert.ok(!presses(top('pegasus-submit-countdown', { lost: true })).includes('deb.leave'), 'with nothing answering nobody knows that it still counts');
});

test('the disconnect counts with Stop, and says so when it is done', () => {
  const counts = debriefViews.disconnecting(), t = top(counts.told);
  assert.match(t.sentence!.text, /^Disconnecting XAMPLE1 in 8 s\.$/);
  assert.deepEqual([t.act, t.buttons.link!.press, (t.buttons.link!.args as { round: number }).round], ['act.disconnect', 'dis.stop', 3]);
  assert.deepEqual(steps(t), ['Report sent: done', 'Disconnecting XAMPLE1: work', 'Off VATSIM: toCome']);
  const done = top(debriefViews.done().told);
  assert.deepEqual(steps(done), ['Report sent: done', 'Off VATSIM: done']);
  assert.equal(done.net.text, 'Was on VATSIM');
});

test('risk 2: without a landing rate no large figure is made up, and the sentence says so', () => {
  const t = top('vatsim-cruise', {}, loadDebrief('cant-tell'), false);
  assert.ok(!value(t, 'deb.land')?.figure);
  assert.equal(t.sentence!.text, 'The landing was not recorded.');
  assert.ok(!JSON.stringify([t.values, belowOf(loadDebrief('cant-tell'), false).touch]).match(/"0( |")/), 'never a 0');
});

test('without G the rate is the large figure, with its place in the band', () => {
  const s = debriefViews.done().told, d = whole((x) => { x.figures.touchdown!.g = null; });
  s.flight!.figures.touchdown!.g = null;
  const land = value(top(s, {}, d), 'deb.land')!;
  assert.deepEqual([land.figure, land.unit, land.lead], ['150', 'ft/min', true]);
});

test('risk 3: every score has its parts and how it is made', () => {
  const { scores } = belowOf(whole(), false);
  assert.deepEqual(scores.map((s) => s.id), ['landing', 'flight']);
  for (const s of scores) {
    assert.ok(s.parts.length >= 4 && s.how.measure.method.length > 0, s.id);
    for (const p of s.parts) assert.ok(p.points ? p.points !== '0' && p.why : /^Left out\. |^Not recorded/.test(p.why), JSON.stringify(p));
  }
});

test('risk 4: where the next flight also disconnects, the sentence says it and the press carries it', () => {
  const plain = top(debriefViews.done().told), s = with_('vatsim-disconnect', () => {});
  assert.deepEqual([(plain.buttons.quiet!.args as { disconnect: boolean }).disconnect, /disconnects/.test(plain.sentence!.second ?? '')], [false, false]);
  s.flight!.disconnectsOnNext = true;
  const t = top(s);
  assert.match(t.sentence!.second!, /Fly on from here also disconnects XAMPLE1 from VATSIM\.$/);
  assert.equal((t.buttons.quiet!.args as { disconnect: boolean }).disconnect, true);
});

test('risk 6: a stored flight has no press that sends, ends or disconnects, whatever is open now', () => {
  for (const now of ['pegasus-submit-countdown', 'vatsim-disconnect', 'pegasus-send'] as const) {
    const t = top(now, {}, whole(), false);
    assert.deepEqual([presses(t), t.steps, t.act, t.open.length, value(t, 'deb.report')], [[], null, null, 0, undefined], now);
  }
});

test('the whole line is flown; a part off the network and a part that was not recorded lie on it', () => {
  const off: LineStretch = { from: 5, to: 6, kind: 'flownOffline', label: null }, t = top(debriefViews.done().told, {}, whole(), true, [off]);
  assert.deepEqual(t.line.stretches, [{ from: 0, to: 12.6, kind: 'flown', label: null }, off]);
  const { told, debrief } = debriefViews.stored(), missed = top(told, {}, debrief, false).line.stretches.find((x) => x.kind !== 'flown')!;
  assert.ok(missed.kind === 'aheadUnknown' && missed.from > 4.4 && missed.to < 8.2 && missed.label === 'not recorded 10:21Z to 10:26Z', JSON.stringify(missed));
});
