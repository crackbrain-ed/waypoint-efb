import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { debriefViews, parked, unreadViews, whole } from '../testing/debriefViews.ts';
import { homeNotes } from '../insightsHome.ts';
import { load, loadDebrief, type Name } from '../testing/snapshots.ts';
import type { Debrief, PlanAsk, Reason, Snapshot } from '../state.ts';
import { activities as maps } from '../wire/activities.ts';
import { live } from '../wire/select.ts';
import { askRows } from './asks.ts';
import { belowOf } from './debrief/below.ts';
import { debriefTop, type Asked } from './debrief/debrief.ts';
import { realOf } from './insights/flight.ts';
import { trouble } from './trouble.ts';
import type { LineStretch } from './linePlace.ts';
import { pathOf, seenTimes } from './debrief/path.ts';
import { stepsLeft } from './debrief/report.ts';
import { headOf } from './head.ts';
import { pictureOf } from './picture.ts';
import { drawnOf, endOfLine, layoutOf, viewOf } from '../ui/line/geometry.ts';
import { netOf } from './net.ts';

const quiet: Asked = { lost: false, unread: null, maps };
const top = (told: Snapshot | Name, more: Partial<Asked> = {}, d: Debrief | null = whole(), own = true, offline?: LineStretch[]) => debriefTop(typeof told === 'string' ? load(told) : told, d, own, { ...quiet, ...more }, offline)!;
const steps = (t: ReturnType<typeof top>) => t.steps?.steps.map((s) => `${s.name}: ${s.state}`) ?? null;
const presses = (t: ReturnType<typeof top>) => Object.values(t.buttons).filter((b) => b !== null).map((b) => b.press);
const value = (t: ReturnType<typeof top>, wire: string) => t.values.find((v) => v.wire === wire);
const asks = (s: Snapshot, id: PlanAsk['id']) => s.flight!.asks!.find((a) => a.id === id)!;
const with_ = (name: Name, change: (s: Snapshot) => void) => { const s = load(name); change(s); return s; };

test('risk 1: every state of the report has its own words and steps', () => {
  const said = (name: Name) => { const t = top(name); return [(t.sentence ?? t.questions![0].sentence).tone, t.act, steps(t)]; };
  assert.deepEqual(said('pegasus-complete-countdown'), ['working', 'act.report', ['Complete in Pegasus: work', 'Submit in Pegasus: toCome', 'Report sent: toCome']]);
  assert.deepEqual(said('pegasus-submit-countdown'), ['working', 'act.report', ['Complete in Pegasus: done', 'Submit in Pegasus: work', 'Report sent: toCome']]);
  // Which of the two presses it is once the countdown is over, is the core's own step.
  assert.deepEqual(said('pegasus-complete-pressed'), ['working', 'act.report', ['Complete in Pegasus: work', 'Submit in Pegasus: toCome', 'Report sent: toCome']]);
  assert.deepEqual(said('pegasus-send'), ['turn', 'act.report', ['Complete in Pegasus: done', 'Submit in Pegasus: turn', 'Report sent: toCome']]);
  assert.deepEqual(said('pegasus-cant-tell'), ['caution', 'act.report', ['Complete in Pegasus: done', 'Submit in Pegasus: stopped', 'Report sent: toCome']]);
  // A core that does not name its step: none is marked, and none is said to be done.
  assert.ok(steps(top(with_('pegasus-send', (s) => { s.flight!.steps = []; s.steps = []; })))!.every((x) => x.endsWith(': toCome')));
  assert.equal(top('pegasus-cant-tell').sentence!.text, asks(load('pegasus-cant-tell'), 'completePegasus').line, 'why it stopped is the word of the core');
  assert.match(top('pegasus-submit-countdown').questions![0].sentence.text, /^Sending your report in Pegasus in \d+ s\.$/);
});

/** What stands under the words: the presses of the one sentence, or of every row. */
const under = (t: ReturnType<typeof top>) => (t.questions ? [...(t.ending ? noted(t) : []), ...t.questions.flatMap((q) => q.presses)] : noted(t));
const noted = ({ note }: ReturnType<typeof top>) => (note ? [...(note.filled ? [note.filled] : []), ...note.answers, ...note.ways] : []);
test('in every state after the landing each thing asked has its presses under it, one button at most is filled, and the pilot can end the flight', () => {
  const ENDS = ['deb.flyOn', 'deb.done', 'end.noReport', 'more.end', 'end.stay'];
  let states = 0;
  for (const [name, make] of Object.entries({ ...debriefViews, ...unreadViews })) for (const afterRestart of [false, true]) for (const canSend of [false, true]) for (const mayBeSent of [false, true]) for (const sends of canSend ? [undefined, 'works', 'waits'] as const : [undefined]) for (const also of ['', 'parked', 'not saved']) {
    const view = make(), s = view.told, report = s.flight?.report;
    if (!view.own || (!report && (afterRestart || canSend || mayBeSent))) continue;
    if (report) Object.assign(report, { afterRestart, canSend, mayBeSent, sends, waitsFor: sends === 'waits' ? 'Waiting for Pegasus.' : undefined });
    if (also === 'parked') parked(s);
    if (also === 'not saved') broken(s);
    const t = top(s, { unread: 'unread' in view ? view.unread : null }, view.debrief), edge = Object.values(t.buttons).filter((b) => b !== null), its = under(t), at = [name, { afterRestart, canSend, mayBeSent, sends }, also].map((x) => JSON.stringify(x)).join(' ');
    const filled = [t.buttons.filled, t.note?.filled, ...(t.questions ?? []).flatMap((q) => q.presses.filter((p) => p.kind === 'filled'))].filter((b) => b != null), asks = !!t.questions?.some((q) => q.key === 'question') || (!!t.ending && !t.ending.folded) || (!!report?.afterRestart && !sends && !t.ending);
    assert.ok(filled.length <= 1, `${at}: ${filled.map((b) => b.label)}`);
    assert.deepEqual(edge.map((b) => b.press), asks ? [] : ['deb.flyOn'], at);
    assert.ok([...edge, ...its].some((b) => ENDS.includes(b.press)) || its.some((b) => b.press === 'dis.skip'), `${at}: no way to end it`);
    // The button at the edge stands out only once nothing is left, and none of a state does while wayPoint is at work.
    if (t.buttons.filled) assert.ok(s.flight!.allOver && !t.steps?.steps.some((x) => x.state !== 'done'), at);
    if (t.steps?.work && !asks) assert.ok(filled.every((b) => b.press === 'fly.openTracker'), at);
    // What counts down has its Stop, and nothing else is called so.
    const counts = [s.pegasus && live.trackerCountdown(s) && !s.flight!.endQuestion ? 'deb.leave' : null, s.flight!.asks?.some((a) => a.id === 'disconnect' && a.countdown) && !s.flight!.endQuestion ? 'dis.stop' : null].filter((x) => x !== null);
    assert.deepEqual(its.filter((b) => b.label === 'Stop').map((b) => b.press), counts, at);
    // The report that waits for the pilot has the way to the tracker, and both words about it.
    if (t.steps?.steps.some((x) => x.name === 'Submit in Pegasus' && x.state === 'turn') && sends !== 'works') for (const press of ['fly.openTracker', 'deb.done', ...(report?.afterRestart && canSend && !sends ? ['deb.reportSend'] : []), ...(mayBeSent || !canSend || sends ? ['dis.done'] : [])])
      assert.ok(its.some((b) => b.press === press) || (press === 'fly.openTracker' && asks && canSend && !sends), `${at}: ${press}`);
    // Once it is told to send there is nothing to send again, and while it may be going out nobody says that there is none.
    if (sends && !t.ending) for (const press of ['deb.reportSend', ...(sends === 'works' ? ['deb.done', 'dis.done', 'fly.openTracker'] : [])]) assert.ok(![...its, ...t.open.flatMap((o) => o.presses)].some((b) => b.press === press && (b.args as { ask?: string }).ask !== 'disconnect'), `${at}: ${press}`);
    states++;
  }
  assert.ok(states > 150, `${states} states`);
});

test('the small steps under On blocks are those to come and those done: the one at work has its sentence', () => {
  const drawn = (t: ReturnType<typeof top>) => stepsLeft(t.steps)?.steps.map((x) => `${x.name}: ${x.state}`) ?? null;
  assert.deepEqual(drawn(top('pegasus-complete-countdown')), ['Submit in Pegasus: toCome', 'Report sent: toCome']);
  assert.deepEqual(drawn(top(debriefViews.done().told)), ['Report sent: done', 'Off VATSIM: done']);
  assert.equal(drawn(top('on-stand')), null);
});

test('after a restart in the middle of the end the plain line says so, and every step still comes before it', () => {
  const again = (s: Snapshot) => { s.flight!.startedAgainAt = '2026-01-01T21:52:10Z'; };
  const { sentence } = top(with_('on-stand', again));
  assert.deepEqual([sentence!.tone, sentence!.icon, sentence!.text, sentence!.second], ['plain', 'info', 'wayPoint started again at 21:52Z.', 'Nothing is sent or pressed twice.']);
  for (const name of ['pegasus-send', 'pegasus-cant-tell', 'pegasus-submit-countdown'] as const)
    assert.ok(!JSON.stringify(top(with_(name, again)).rows).includes('started again'), name);
  assert.ok(!JSON.stringify(top(with_('on-stand', again), {}, whole(), false).sentence).includes('started again'), 'a flight of the Logbook');
  // With no step left the core takes the time away, and the finding stands again.
  assert.deepEqual(top('on-stand').sentence!.text, homeNotes(whole()).map((n) => n.text).join(' '));
});

test('slew between the take-off and the landing is said above the countdown of the report, and in the debrief', () => {
  const at = (from: string, to: string, broken = false) => ({ from: `2026-01-01T${from}Z`, to: `2026-01-01T${to}Z`, broken }), slew = at('10:41:10', '10:44:50');
  const said = (name: Name, on = slew) => top(with_(name, (s) => { s.flight!.figures.slew = on; })).questions?.map((q) => q.sentence.text) ?? [];
  for (const name of ['pegasus-complete-countdown', 'pegasus-submit-countdown'] as const) {
    const [first, second] = said(name);
    assert.equal(first, 'Slew was on from 10:41Z to 10:44Z.');
    assert.match(second, / in \d+ s\.$/);
  }
  assert.ok(!said('pegasus-send').some((x) => x.startsWith('Slew')), 'nothing goes out by itself');
  const lines = (on?: typeof slew) => { const d = whole(); if (on) d.figures.slew = on; return belowOf(d, false).summary?.lines.filter((l) => l.text.startsWith('Slew')).map((l) => l.text) ?? []; };
  assert.deepEqual([lines(), lines(slew), lines(at('10:41:10', '11:20:00', true)), lines(at('10:41:10', '10:41:40'))],
    [[], ['Slew was on from 10:41Z to 10:44Z.'], ['Slew was on at times from 10:41Z to 11:20Z.'], ['Slew was on at 10:41Z.']]);
  const both = whole(); both.figures.slew = slew;
  assert.ok(!JSON.stringify(belowOf(both, false, true).summary).includes('Slew'), 'once on the page');
});

test('each rejected take-off is one line of the debrief, with what was read of it and no verdict', () => {
  const d = whole(), at = '2026-01-01T10:26:41Z';
  d.rejected = [{ at, topKt: 143.4, runway: 'Runway 27' }, { at, topKt: null, runway: 'Runway 09' }, { at, topKt: null, runway: null }];
  assert.deepEqual(belowOf(d, false).summary!.lines.slice(0, 3).map((l) => l.text),
    ['Take-off rejected at 10:26Z, runway 27, top speed 143 kt.', 'Take-off rejected at 10:26Z, runway 09.', 'Take-off rejected at 10:26Z.']);
});

test('a sim that ran at another rate is one line of the debrief', () => {
  const line = (rate: number, varied = false, broken = false) => { const d = whole(); d.figures.simRate = { from: '2026-01-01T10:41:00Z', to: '2026-01-01T10:55:00Z', broken, rate, varied }; return belowOf(d, false).summary!.lines[0].text; };
  assert.deepEqual([line(4), line(0.5), line(8, true), line(4, false, true)], ['The sim ran at x4 from 10:41Z to 10:55Z.', 'The sim ran at x0.5 from 10:41Z to 10:55Z.', 'The sim ran at up to x8 from 10:41Z to 10:55Z.', 'The sim ran at x4 at times from 10:41Z to 10:55Z.']);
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

test('a report the tracker only began to send may be sent: it is never called sent, and the pilot\'s word is one press away', () => {
  const t = top(with_('pegasus-send', (s) => { Object.assign(asks(s, 'completePegasus'), { state: 'seen', closedAt: s.now }); s.flight!.report = { canSend: false, mayBeSent: true, afterRestart: false }; })), line = 'Your report may already be sent. Look in Pegasus before you press anything.';
  assert.deepEqual([t.sentence!.tone, t.sentence!.text, value(t, 'deb.report')!.figure, steps(t)], ['caution', line, 'May be sent', ['Submit in Pegasus: done', 'Report sent: stopped']]);
  assert.equal(t.note!.filled!.press, 'fly.openTracker');
  assert.deepEqual(under(t).map((b) => [b.press, b.label]), [['fly.openTracker', 'Open Pegasus'], ['dis.done', "It's sent"], ['deb.done', 'Finish without it']]);
});

test('while the window of the ask is at work the step is at work, whatever the name of its state; at rest it is the pilot\'s', () => {
  const told = (change: (a: PlanAsk) => void) => steps(top(with_('pegasus-complete-pressed', (s) => change(asks(s, 'completePegasus')))))![0];
  for (const at of ['pressed', 'complete', 'aNewName']) assert.equal(told((a) => { a.window = 'working'; a.activity = { ...a.activity!, at } as PlanAsk['activity']; }), 'Complete in Pegasus: work', at);
  assert.equal(told((a) => { a.window = undefined; a.activity = undefined; }), 'Complete in Pegasus: turn');
});

const asked = (t: ReturnType<typeof top>) => t.questions?.map((q) => [q.key, ...q.presses.map((p) => `${p.kind} ${p.press}`)]) ?? null;

test('risk 5: the press that stops a countdown stands there while it counts, with its round, and also while the question is asked', () => {
  const s = load('pegasus-submit-countdown'), count = live.trackerCountdown(s)!, alone = top(s), again = structuredClone(s);
  Object.assign(again.flight!.report!, { afterRestart: true, sends: undefined });
  const both = top(again);
  assert.deepEqual([asked(alone), alone.sentence, presses(alone)], [[['report', 'quiet deb.leave']], null, ['deb.flyOn']], 'beside its sentence, and nowhere else');
  assert.deepEqual(asked(both), [['report', 'quiet deb.leave'], ['question', both.questions![1].presses[0].press === 'deb.reportSend' ? 'filled deb.reportSend' : 'filled fly.openTracker', ...(s.flight!.report!.canSend ? [] : ['link dis.done']), 'link deb.done']]);
  assert.deepEqual(presses(both), [], 'the page has no second filled button, and Fly on waits for the answer');
  assert.match(both.questions![1].sentence.text, /is not sent yet\.$/);
  for (const leave of [alone.questions![0].presses[0], both.questions![0].presses[0]]) {
    assert.deepEqual([leave.label, leave.name, leave.press, leave.args, leave.disabled], ['Stop', 'Stop: the step in Pegasus', 'deb.leave', { flight: count.flightId, round: count.round }, false]);
  }
  assert.ok(!under(top('pegasus-send')).some((b) => b.press === 'deb.leave'));
  const lost = top(debriefViews.both().told, { lost: true });
  assert.deepEqual([lost.questions, presses(lost).includes('deb.leave')], [null, false], 'with nothing answering nobody knows that it still counts');
});

test('risk 5: the report and the disconnect that count at once have a press each', () => {
  const t = top(debriefViews.both().told);
  assert.deepEqual(asked(t), [['report', 'quiet deb.leave'], ['disconnect', 'quiet dis.stop']]);
  assert.deepEqual(t.questions!.map((q) => (q.presses[0].args as { round: number }).round), [live.trackerCountdown(debriefViews.both().told)!.round, 3]);
  assert.match(t.questions!.map((q) => q.sentence.text).join(' '), /^Sending your report in Pegasus in \d+ s\. wayPoint disconnects you from VATSIM in 24 s\.$/);
  assert.deepEqual(presses(t), ['deb.flyOn']);
});

test('a report that waits for the pilot stands beside a disconnect that counts, which comes last', () => {
  const s = debriefViews.both().told, held = debriefViews.held().told;
  Object.assign(asks(s, 'completePegasus'), asks(held, 'completePegasus'));
  s.flight!.report = held.flight!.report;
  s.pegasus = undefined;
  const t = top(s);
  assert.deepEqual(asked(t)!.filter(([key]) => key !== 'also'), [['rest', 'filled fly.openTracker', 'link dis.done', 'link deb.done'], ['disconnect', 'quiet dis.stop']]);
  assert.equal(asked(t)!.at(-1)![0], 'disconnect');
  assert.deepEqual(presses(t), ['deb.flyOn']);
});

test('whether the report is being sent is the word of the core, also after a restart: it works, waits for something, or ended unsent', () => {
  const after = (view: keyof typeof debriefViews, more: object = {}) => { const s = debriefViews[view]().told; Object.assign(s.flight!.report!, { afterRestart: true }, more); return top(s); };
  const has = (t: ReturnType<typeof top>) => under(t).map((b) => b.label);
  assert.deepEqual(has(after('counting')), ['Stop']);
  assert.deepEqual(has(after('pressed')), []);
  const held = after('held'), said = held.questions?.find((q) => q.key === 'rest')?.sentence ?? held.sentence!;
  assert.deepEqual([said.text, has(held)], ['wayPoint needs you: open wayPoint, or press Complete Flight in Pegasus yourself.', ['Open Pegasus', "It's sent", 'Finish without it']]);
  // Stopped after "Send it", and a Submit that nothing proves.
  assert.deepEqual(has(after('your turn')), ['Open Pegasus', "It's sent", 'Finish without it']);
  assert.deepEqual(has(after('stopped')), ['Open Pegasus', "It's sent", 'Finish without it']);
  assert.deepEqual(has(after('your turn', { canSend: true })), ['Send it', 'Finish without it']);
});

const broken = (s: Snapshot) => { s.recorder = { ...s.recorder, state: 'failed' }; return s; };
test('that the flight is not saved comes first, and no press goes for it', () => {
  const plain = top(debriefViews.done().told), t = top(broken(debriefViews.done().told));
  assert.deepEqual([t.sentence!.tone, t.sentence!.text], ['failed', "wayPoint can't save the flight."]);
  assert.deepEqual(presses(t), presses(plain));
  for (const [name, first] of [['counting', 'report'], ['your turn', 'rest'], ['disconnecting', 'disconnect']] as const) {
    const was = top(debriefViews[name]().told), each = (of: typeof was) => [...presses(of), ...under(of).map((p) => p.press)].sort(), now = top(broken(debriefViews[name]().told));
    assert.deepEqual(now.questions!.map((q) => q.key), ['trouble', first], name);
    assert.deepEqual(each(now), each(was), name);
  }
  const off = broken(load('vatsim-disconnect'));
  off.flight!.disconnectsOnNext = true;
  assert.match(JSON.stringify(top(off).questions ?? top(off).sentence), /Fly on from here also disconnects XAMPLE1/);
  assert.match(top(broken(debriefViews.done().told), { lost: true }).sentence!.second!, /can't save the flight/);
});

test('settings that can\'t be read are said too', () => {
  const s = debriefViews.done().told;
  s.plugins = [{ id: 'example', on: false, runs: false, reason: 'The settings file can\'t be read.' }] as unknown as Snapshot['plugins'];
  assert.equal(trouble(s)?.text, "Your settings were not read.");
  assert.equal(top(s).sentence!.text, "Your settings were not read.");
  assert.match(top(broken(s)).sentence!.second!, /Your settings were not read\./);
});

test('without a recorded landing the list with the flight has its way in on the first value', () => {
  const s = debriefViews.done().told, d = whole((x) => { x.figures.touchdown = null; x.gates = []; });
  s.flight!.figures.touchdown = null;
  s.flight!.asks = [];
  const t = top(s, {}, d), said = t.values[0].more.rows.map((r) => r.label);
  assert.ok(!t.values.some((v) => v.lead));
  assert.ok(['Flown', 'Landing fuel', 'Flight'].every((name) => said.includes(name)), said.join());
  assert.match(JSON.stringify(t.values[0].more.rows), /The flight is saved\./);
  assert.ok(belowOf(d, false).times.legs.some((l) => l.id === 'flown' && l.text === '198 NM'), 'and the distance stands with the times');
  assert.ok(!belowOf(whole((x) => { x.figures.distanceNm = null; }), false).times.legs.some((l) => l.id === 'flown'), 'never 0');
});

test('the disconnect counts with Stop, and says so when it is done', () => {
  const counts = debriefViews.disconnecting(), t = top(counts.told), at = t.questions![0], stop = at.presses[0];
  const words = ['wayPoint disconnects you from VATSIM in 8 s.', 'Press Stop to stay online.'];
  assert.deepEqual([at.sentence.text, at.sentence.second, stop.label], [...words, 'Stop']);
  // Once it is stopped nothing says so any more.
  const stopped = debriefViews.disconnecting().told;
  Object.assign(asks(stopped, 'disconnect'), { countdown: undefined, activity: undefined, window: undefined, stoppedByPilot: true, said: true, line: 'Stopped. Disconnect in vPilot when you like.' });
  assert.doesNotMatch(JSON.stringify([top(stopped).sentence, top(stopped).questions]), /disconnects you|Press Stop/);
  assert.deepEqual([t.act, t.questions!.length, stop.press, stop.name, (stop.args as { round: number }).round, t.buttons.link], ['act.disconnect', 1, 'dis.stop', 'Stop: disconnecting', 3, null]);
  // Before the debrief is there the ask stands by itself.
  const alone = askRows.disconnect.presses({ s: counts.told, ask: asks(counts.told, 'disconnect'), flight: 'f', lost: false, works: true }).ways[0];
  assert.ok(alone);
  assert.deepEqual([alone.press, alone.label, alone.name], ['dis.stop', 'Stop', 'Stop: disconnecting']);
  assert.deepEqual(steps(t), ['Report sent: done', 'Disconnecting XAMPLE1: work', 'Off VATSIM: toCome']);
  const done = top(debriefViews.done().told);
  assert.deepEqual(steps(done), ['Report sent: done', 'Off VATSIM: done']);
  assert.equal(done.net.text, 'Was on VATSIM');
});

test('the head knows that the pilot left, also when the network gives no fresh answer, and guesses it nowhere else', () => {
  type Net = 'online' | 'notConnected' | 'unknown' | undefined;
  const head = (end: string | null, state: Net) => {
    const s = debriefViews.done().told, f = s.flight!, ask = f.asks!.find((a) => a.id === 'disconnect')!;
    f.values!.network = load('vatsim-disconnect').flight!.values!.network;
    f.network = state && { ...load('vatsim-disconnect').flight!.network!, state };
    if (end) Object.assign(ask, { state: end }); else f.asks = f.asks!.filter((a) => a !== ask);
    return top(s).net.text;
  };
  const over = 'Was on VATSIM', none = 'VATSIM?', on = 'On VATSIM';
  // The step that leaves, then the head by what the network says: online, not connected, no fresh answer, nothing.
  for (const [end, ...said] of [
    ['seen', on, over, over, over], ['current', on, 'Not online', none, none], ['waiting', on, 'Not online', none, none], ['skipped', on, over, none, none], ['done', on, over, none, none], [null, on, 'Not online', none, none],
  ] as [string | null, ...string[]][]) assert.deepEqual((['online', 'notConnected', 'unknown', undefined] as Net[]).map((state) => head(end, state)), said, String(end));
  // As the core tells it: vatsim-debrief.json.
  const told = load('vatsim-debrief');
  assert.equal(told.flight!.network!.state, 'unknown');
  assert.equal(top(told).net.text, over);
  // In flight the same missing answer stays one that can't be told.
  const flying = load('vatsim-cruise');
  flying.flight!.network!.state = 'unknown';
  assert.equal(netOf(flying, { lost: false }).text, none);
});

test('risk 2: without a landing rate no large figure is made up, and the sentence says so', () => {
  const t = top('vatsim-cruise', {}, loadDebrief('cant-tell'), false);
  assert.ok(!value(t, 'deb.land')?.figure);
  assert.equal(t.sentence!.text, 'The landing was not recorded.');
  assert.ok(!JSON.stringify([t.values, belowOf(loadDebrief('cant-tell'), false).touch]).match(/"0( |")/), 'never a 0');
});

test('a flight that was rejected and never flew says so once, and tells no landing', () => {
  const { told, debrief } = debriefViews.returned(), t = top(told, {}, debrief, false);
  assert.equal(t.sentence!.text, "This flight didn't take off.");
  assert.ok(!value(t, 'deb.stable') && !value(t, 'deb.land')?.figure && !/landing was/.test(JSON.stringify([t.sentence, t.values])));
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
    for (const p of s.parts) assert.ok(p.points !== '0' && p.why, JSON.stringify(p));
  }
  const why = (d: Debrief) => belowOf(d, false).scores.flatMap((s) => s.parts.filter((p) => p.points === null).map((p) => [p.id, p.why]));
  const old = 'Not counted for flights before 1.0.16.';
  assert.deepEqual(why(whole()), [['aiming', old], ['centreline', old], ['onTime', 'There is no schedule to be on.'], ['fuel', "wayPoint can't read fuel yet."]]);
});

test('risk 4: where the next flight also disconnects, the sentence says it and the press carries it', () => {
  const plain = top(debriefViews.done().told), s = with_('vatsim-disconnect', () => {});
  assert.deepEqual([(plain.buttons.filled!.args as { disconnect: boolean }).disconnect, /disconnects/.test(plain.sentence!.second ?? '')], [false, false]);
  s.flight!.disconnectsOnNext = true;
  const t = top(s);
  assert.match(t.sentence!.second!, /Fly on from here also disconnects XAMPLE1 from VATSIM\.$/);
  assert.equal((t.buttons.quiet!.args as { disconnect: boolean }).disconnect, true);
});

test('a flight that did not end as planned says so first, with the airport it ended at', () => {
  const said = (ended: Debrief['ended']) => top('vatsim-cruise', {}, whole((d) => { d.ended = ended; }), false).sentence!;
  assert.deepEqual([said({ kind: 'returned', airport: 'XEXA' }).text, said({ kind: 'diverted', airport: 'XEXC' }).text, said({ kind: 'awayFromAirport', airport: null }).text], ['Turned back to XEXA.', 'Diverted to XEXC.', 'Landed away from any airport.']);
  assert.equal(said({ kind: 'diverted', airport: 'XEXC' }).second, said(undefined).text, 'what the debrief found stays');
  assert.deepEqual([said({ kind: 'stoppedAfterLanding', airport: 'XEXB' }).text, said({ kind: 'stoppedAfterLanding', airport: null }).text], ['Stopped after landing at XEXB.', 'Stopped after landing.']);
  // Stopped in the air the line ends where it was last seen, short of a landing.
  const cut = whole((d) => { d.ended = { kind: 'stoppedInFlight', airport: null }; Object.assign(d.figures, { landedAt: null, onBlocksAt: null, touchdown: null }); }), t = top('vatsim-cruise', {}, cut, false);
  assert.equal(t.sentence!.text, 'Stopped in flight.');
  assert.equal(t.line.aircraft.at, seenTimes(cut).at(-1)![1]);
});

test('risk 6: a stored flight has no press that sends, ends or disconnects, whatever is open now', () => {
  for (const now of ['pegasus-submit-countdown', 'vatsim-disconnect', 'pegasus-send'] as const) {
    const t = top(now, {}, whole(), false);
    assert.deepEqual([presses(t), t.steps, t.act, t.open.length, value(t, 'deb.report')], [[], null, null, 0, undefined], now);
  }
});

test('the whole line is flown; a part off the network and a part that was not recorded lie on it', () => {
  const off: LineStretch = { from: 5, to: 6, kind: 'flownOffline', label: null }, t = top(debriefViews.done().told, {}, whole(), true, [off]);
  assert.deepEqual(t.line.stretches, [{ from: -1, to: 15.5, kind: 'flown', label: null }, off]);
  const { told, debrief } = debriefViews.stored(), missed = top(told, {}, debrief, false).line.stretches.find((x) => x.kind !== 'flown')!;
  assert.ok(missed.kind === 'aheadUnknown' && missed.from > 5.4 && missed.to < 9.2 && missed.label === 'not recorded 10:21Z to 10:26Z', JSON.stringify(missed));
});

test('of a flight of which nothing was recorded no part of the line is drawn as flown', () => {
  const { told, debrief } = debriefViews.unrecorded(), d = structuredClone(debrief!) as Debrief;
  assert.equal(d.profile.points.length, 0);
  const m = pathOf(told as Snapshot, d, false);
  assert.deepEqual(m.stretches, [{ from: m.start, to: m.aircraft.at, kind: 'aheadUnknown', label: 'not recorded' }]);
});

test('risk 5: with the switch off the report is the pilot\'s: wayPoint says that it never files it, counts nothing down and has no press that sends it', () => {
  const s = load('vamsys-complete');
  assert.equal(live.trackerCountdown(s) ?? null, null);
  assert.match(`${top(s).sentence!.text} ${top(s).sentence!.second}`, /^Complete the flight in Pegasus\. Press Complete Flight, then Submit there\. wayPoint never sends it for you\./);
  const all = under(top(s)).map((b) => b.press);
  assert.ok(all.length && !all.some((p) => p === 'deb.reportSend' || p === 'deb.leave'), all.join());
});

test('to complete the flight keeps its title, with and without the promise, also where a job stands beside it', () => {
  const core = (file: string) => readFileSync(new URL(`../../../WayPoint.Core/Plans/${file}.cs`, import.meta.url), 'utf8');
  assert.ok(core('PlanFlow').includes('"Press Complete Flight, then Submit there." + NeverSends') && core('PlanFlow').includes('NeverSends = " wayPoint never sends it for you."'));
  assert.ok(core('PlanFlow.Tracker').includes('line.Replace(NeverSends, "", '), 'what is no longer true goes by the same words');
  for (const promise of [' wayPoint never sends it for you.', '']) for (const activity of [undefined, { at: 'stopped', since: '2026-01-10T10:00:00+00:00' }]) {
    const t = top(with_('vamsys-complete', (s) => { Object.assign(asks(s, 'completePegasus'), { line: `Press Complete Flight, then Submit there.${promise}`, activity }); }));
    const said = t.questions?.find((q) => q.key === 'rest')?.sentence ?? t.sentence!;
    assert.ok(`${said.text} ${said.second}`.startsWith(`Complete the flight in Pegasus. Press Complete Flight, then Submit there.${promise}`), JSON.stringify(said));
  }
});

test('risk 3: a debrief that was not read has one press that reads it again, alone and beside what is left to do', () => {
  for (const name of ['pegasus-send', 'vamsys-complete']) for (const over of [true, false]) {
    const t = top(with_(name, (s) => { if (over) Object.assign(asks(s, 'completePegasus'), { state: 'seen', closedAt: s.now }); }), { unread: 'No answer.' }, null);
    const all = [...presses(t), ...under(t).map((x) => x.press)];
    assert.equal(all.filter((x) => x === 'deb.again').length, 1, `${name} ${over}: ${all.join()}`);
    assert.equal(all.filter((x) => x === 'deb.flyOn').length, 1, `${name} ${over}: ${all.join()}`);
  }
});

test('a report that wayPoint holds back says why, beside the way to the tracker and never beside a press that sends', () => {
  const held = 'This flight did not end at its planned airport, so wayPoint sends no report. Finish it in Pegasus yourself.';
  for (const mayBeSent of [true, false]) {
    const s = load('pegasus-send');
    s.flight!.report = { canSend: false, mayBeSent, afterRestart: true, held };
    const t = top(s), said = t.questions?.find((q) => q.key === 'question')?.sentence ?? t.sentence!;
    assert.ok(`${said.text} ${said.second}`.includes(held), JSON.stringify(said));
    const its = under(t).map((b) => b.press);
    assert.equal(t.note!.filled!.press, 'fly.openTracker');
    assert.ok(!its.includes('deb.reportSend'));
    // Sent there by the pilot, or with no report to come: each is one press.
    for (const id of ['dis.done', 'deb.done']) assert.ok(its.includes(id), `${id}, may be sent: ${mayBeSent}`);
  }
});

test('the touchdown point says about until the sim gave the place, and why where it can\'t be told', () => {
  const point = (value: number | null, exact: number, reason: Reason | null = null) => belowOf(whole((x) => {
    x.metrics['landing.point'] = { value, unit: 'ft', confidence: value === null ? 'cantTell' : 'computed', reason };
    x.metrics['landing.exact'] = { value: exact, unit: 'exact', confidence: 'computed', reason: null };
  }), false).touch.facts.find((f) => f.id === 'point')!;
  assert.equal(point(1400, 0).text, 'about 1,400 ft past the threshold');
  assert.equal(point(1400, 1).text, '1,400 ft past the threshold');
  assert.equal(point(-100, 0).text, 'about 100 ft before the threshold');
  assert.deepEqual([point(null, 0, 'noRunwayMatch').missing, point(null, 0, 'noRunwayMatch').note], [true, "wayPoint doesn't know the runway of this landing."]);
  assert.equal(point(null, 0, 'noRunwayData').note, 'wayPoint has no runway data.');
});

test('a flight ends at On blocks, with its stand where that was read and seen, and only of the airport the page tells', () => {
  const s = debriefViews.done().told, d = whole(), end = (t: ReturnType<typeof top>) => { const { id, state, note } = t.line.nodes.at(-1)!; return [t.line.aircraft.at, id, state, note]; };
  assert.deepEqual(end(top(s)), [15.5, 'on', 'at', 'Stand 4']);
  assert.equal(top(s).line.nodes[0].label, 'Parking 25');
  const told = (ended: Debrief['ended'], airport: string | null, read = true) => { const t = structuredClone(s); t.flight!.keptPlaces![1].airport = airport; return end(top(t, {}, read ? whole((x) => { x.ended = ended; }) : null))[3]; }, moved = structuredClone(s), stored = (keptPlaces?: Debrief['keptPlaces']) => { const { nodes } = top(s, {}, whole((x) => { x.keptPlaces = keptPlaces; }), false).line; return [nodes[0].label, nodes.at(-1)!.note]; };
  const [there, back, away] = [{ kind: 'diverted', airport: 'XEXC' }, { kind: 'returned', airport: 'XEXA' }, { kind: 'awayFromAirport', airport: null }] as const;
  assert.deepEqual([told(there, 'XEXC'), told(back, 'XEXA')], ['Stand 4', 'Stand 4'], 'ended elsewhere and come back');
  assert.deepEqual([told(there, 'XEXB'), told(there, null), told(back, 'XEXC'), told(away, 'XEXC'), told(undefined, 'XEXC')], Array(5).fill(null), 'a stand of another airport than the one it tells');
  assert.deepEqual([told(undefined, null), told(undefined, 'XEXB', false), told(undefined, 'XEXC', false), told(undefined, null, false)], ['Stand 4', 'Stand 4', null, null], 'kept without its airport, and before the recording is read');
  moved.flight!.keptPlaces![1].at = d.startedAt;
  assert.equal(end(top(moved))[3], null, 'the stand it left again');
  const { offBlocksAt, onBlocksAt } = d.figures, at = (stage: 'taxiOut' | 'taxiIn' | 'onStand', time: string | null, name: string, airport: string | null) => ({ stage, at: time, name, airport, rollBegan: null });
  assert.deepEqual([stored(), ...[['XEXA', 'XEXB'], [null, null]].map(([from, to]) => stored([at('taxiOut', offBlocksAt, 'Gate B12', from), at('onStand', onBlocksAt, 'Stand 7', to)]))], [['Parked', null], ['Gate B12', 'Stand 7'], ['Parked', 'Stand 7']], 'from the Logbook');
  assert.deepEqual(stored([at('taxiIn', onBlocksAt, 'Runway 34', 'XEXB')]), ['Parked', null], 'a runway is no stand');
  d.figures.onBlocksAt = s.flight!.figures.onBlocksAt = null;
  assert.deepEqual(end(top(s, {}, d)), [15.5, 'on', 'done', 'not seen']);
});

test('on every width the flight that ended has On blocks with its sign, its time and the stand, and off blocks with its time', () => {
  const s = debriefViews.done().told, { model: wide } = pictureOf(top(s).line, headOf(s), null);
  for (const [width, height, edge] of [[1304, 424, 40], [712, 400, 28], [390, 300, 18], [360, 300, 18], [320, 300, 18]]) for (const small of [null, { height: 56, width: 160 }]) {
    const { nodes, hangs: under } = endOfLine(wide.nodes, width <= 390), model = { ...wide, nodes }, now = drawnOf(model), steps = small && { ...small, under };
    const { stops } = layoutOf(model, now, viewOf(model, now, { width, height, edge }, steps), steps), said = (id: string) => stops.find((s) => s.stop.id === id && s.look !== 'dot'), where = `${width}${steps ? ' with steps' : ''}`;
    const end = said('on');
    assert.ok(end?.signX !== undefined && end.signX >= 0 && end.signX < end.wordsX && end.wordY > end.y, `${where}: the end`);
    assert.deepEqual(['off', 'on'].map((id) => said(id)?.last), ['10:03Z', '10:47Z, Stand 4'], `${where}: off blocks and on blocks`);
    const landing = said('ld');
    assert.deepEqual([under, !!nodes.find((n) => n.id === 'ld')!.above], ['on', width <= 390], `${where}: the steps`);
    if (width <= 390) assert.ok(landing && landing.wordY < landing.y, `${where}: the landing has its words over the line`);
    // The name of the first gate is over its own mark, close to it.
    const first = said('gateOut');
    if (first) assert.ok(Math.abs(first.wordsX - first.x) < 0.01 && Math.abs(first.wordY - first.y) < 40, `${where}: ${first.wordsX - first.x}, ${first.wordY - first.y}`);
  }
});

test("a line kept by an earlier version is said in today's words, in the debrief and in Insights", () => {
  const old = ["In the air: yours can't tell, the real flight can't tell.", "Time to top of climb: can't tell on either side."], now = ['In the air: yours not known, the real flight not known.', 'Time to top of climb: not known on either side.'];
  const d = whole((x) => { x.real!.lines = old.map((words) => ({ topic: 'airTime', words })) as NonNullable<Debrief['real']>['lines']; });
  assert.deepEqual(belowOf(d, false).real!.lines.map((l) => l.text), now);
  const page = { real: { number: null, type: null, compared: true, rows: [], sentences: old } } as unknown as Parameters<typeof realOf>[0];
  assert.deepEqual(realOf(page).sentences, now);
});
