// A time away from the network on the line: every step of the core has its sentence and a way on, each press is the one it says, the times are
// the core's alone, and the plan is found only once the core says so.
import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import type { AwayView, Snapshot } from '../state.ts';
import { called, at, awayOthers, awayViews, HERE } from '../testing/awayViews.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { load } from '../testing/snapshots.ts';
import { learn } from '../tools.ts';
import { presses } from '../wire/presses/index.ts';
import { awayRows, type AwayStep } from './away.ts';
import { stageModel, type StageModel } from './model.ts';

type Built = Extract<StageModel, { built: true }>;
const here = { lost: false };
const built = (s: Snapshot, page = here): Built => { const m = stageModel(s, page); assert.ok(m.built); return m; };
const views: [string, Snapshot][] = Object.entries({ ...awayViews, ...awayOthers }).map(([name, view]) => [name, view()[0]]);
const steps = Object.keys(awayRows) as AwayStep[];
const step = (name: AwayStep, change: Partial<AwayView> = {}) => built(at(name, change));
const value = (m: Built, wire: string) => m.values.find((v) => v.wire === wire);
afterEach(() => learn(wholeCatalogue()));

/** Each step with its filled button, its quiet one and its link. */
const pressed: Record<AwayStep, [filled: string | null, quiet: string | null, link: string | null]> = {
  askLeave: ['away.now', null, 'away.stay'], leaving: [null, null, null], leaveByHand: [null, null, 'away.stay'], away: ['away.back', null, null],
  checking: [null, null, 'away.cancel'], taken: ['away.back', 'away.connect', 'away.cancel'], connectedAs: ['away.connect', null, 'away.cancel'], coordinate: ['away.connect', null, 'away.cancel'],
  observer: ['away.connect', null, 'away.cancel'], cantTellAtc: ['away.connect', null, 'away.cancel'], filingFirst: [null, null, 'away.cancel'], planNotFiled: ['away.connect', null, 'away.cancel'], connecting: [null, null, 'away.cancel'], connectByHand: [null, null, 'away.cancel'],
  lookingForPlan: [null, null, null], planUnread: [null, null, 'away.end'], planWaits: [null, null, 'away.end'], planChanged: ['away.keep', 'away.file', null], planGone: ['away.file', 'dis.filingOpen', 'away.end'],
  planByHand: ['dis.filingOpen', null, 'away.end'], filing: [null, null, null], filingUnknown: ['dis.filingOpen', null, 'away.end'], back: [null, null, null],
};
/** Where wayPoint is at work, or it is over, the core goes on by itself. */
const goesOn: AwayStep[] = ['leaving', 'lookingForPlan', 'filing', 'back'];

test('risk 1: every step and every variant gives a sentence and a way on', () => {
  assert.equal(steps.length, 23);
  for (const [name, s] of [...views, ...steps.map((n): [string, Snapshot] => [n, at(n)])]) {
    const m = built(s), a = s.flight!.away;
    assert.ok(m.sentence?.text, name);
    assert.doesNotMatch(JSON.stringify([m.sentence, m.buttons, m.step]), /undefined|null (?!,)|[\u2012-\u2015]|!|\{\w+\}/, name);
    const ways = [...Object.values(m.buttons), ...(m.step?.questions ?? []).filter((q) => q.key === 'stage').flatMap((q) => [q.filled, q.quiet, ...q.ways])].filter(Boolean).length;
    assert.ok(ways > 0 || !a || goesOn.includes(a.step) || !steps.includes(a.step), `${name} has a way on`);
  }
});

test('risk 1: a step this page does not know shows the line of the core', () => {
  assert.equal(built(awayOthers.unknown()[0]).sentence!.text, 'Something new.');
});

test('a warning on the route comes before the calm of being away, and before nothing else', () => {
  assert.match(built(awayOthers.warned()[0]).sentence!.text, /turbulence/);
  for (const n of steps) if (n !== 'away') assert.doesNotMatch(built(at(n, {}, { s: load('vatsim-cruise') })).sentence!.text, /turbulence/, n);
});

test('risk 1: a stage that is not the cruise has every step too', () => {
  for (const name of ['vatsim-taxi-out', 'vatsim-climb', 'vatsim-descent', 'vatsim-approach']) for (const n of steps) {
    const m = built(at(n, {}, { s: load(name) })), said = n === 'away' ? /You are away|Your aircraft has started down|Come back|turbulence|storm/ : new RegExp(`^${step(n).sentence!.text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}$`);
    assert.match(m.sentence!.text, said, `${name}: ${n}`);
  }
});

test('risk 2: each step has its own presses, and each sends its own value', () => {
  for (const n of steps) {
    const { filled, quiet, link } = step(n).buttons;
    assert.deepEqual([filled, quiet, link].map((b) => b?.press ?? null), pressed[n], n);
  }
  const sends = { 'away.leave': 'leave', 'away.now': 'now', 'away.stay': 'stay', 'away.back': 'back', 'away.connect': 'connect', 'away.file': 'file', 'away.keep': 'keep', 'away.cancel': 'cancel', 'away.end': 'end' };
  for (const [id, value] of Object.entries(sends)) assert.match(String((presses as unknown as Record<string, { send: unknown }>)[id].send), new RegExp(`type: ['"]away['"], press: ['"]${value}['"]`), id);
});

test('risk 2: what the buttons say is what they do', () => {
  const said = (m: Built) => Object.values(m.buttons).flatMap((b) => (b ? [`${b.press}: ${b.label}`] : []));
  assert.deepEqual(said(step('askLeave', { here: HERE })), ['away.now: Leave VATSIM', 'away.stay: Stay online']);
  assert.deepEqual(said(step('taken')), ['away.back: Look again', 'away.connect: Connect anyway', 'away.cancel: Stay away']);
  // Its first press would be "Stay off", which the pilot did not choose.
  const ended = step('taken', { unasked: true });
  assert.deepEqual(said(ended), ['away.connect: Connect anyway', 'away.cancel: Stay off']);
  assert.deepEqual([step('taken').buttons.filled!.first, ended.buttons.filled!.first], ['away.cancel', undefined]);
  assert.deepEqual(said(step('planChanged', { mine: 'a', theirs: 'b' })), ['away.keep: Keep this plan', 'away.file: File it again']);
  assert.deepEqual(said(built(awayViews.stayOff()[0])), ['away.back: Reconnect']);
});

test('risk 3: the time to be back is that of the core, and an empty field gives no figure', () => {
  const s = at('away'), m = built(s), back = s.flight!.away!.backBy!;
  assert.equal(value(m, 'away.need')!.figure, `about ${Math.floor((Date.parse(back.about) - Date.parse(s.now)) / 60000)}`);
  const none = built(at('away', { backBy: null }));
  assert.equal(value(none, 'away.need'), undefined);
  assert.equal(none.line.away ?? null, null, 'and no mark on the line');
  assert.doesNotMatch(JSON.stringify([none.list, none.sentence]), /Be back/);
  // Another time of the core moves it; the figure is not made of the miles.
  const later = at('away', { backBy: { ...back, about: new Date(Date.parse(s.now) + 34.9 * 60000).toISOString() } });
  assert.equal(value(built(later), 'away.need')!.figure, 'about 34');
});

test('risk 3: without the core or the sim nothing is counted down', () => {
  const lost = built(at('away'), { lost: true });
  assert.equal(value(lost, 'away.need'), undefined);
  assert.equal(value(lost, 'away.gone'), undefined);
  assert.equal(lost.line.away ?? null, null);
  const paused = at('away');
  paused.sim.state = 'paused';
  assert.equal(value(built(paused), 'away.need'), undefined);
});

test('risk 3: under three minutes the sentence is amber and calls the pilot back', () => {
  const soon = built(awayViews.soon()[0]);
  assert.deepEqual([soon.sentence!.tone, soon.sentence!.text], ['caution', 'Top of descent in about 2 min. Come back.']);
  assert.equal(soon.line.away!.soon, true);
  const time = (minutes: number, by: 'topOfDescent' | 'atc' = 'topOfDescent', nm = 5) => { const s = at('away'); s.flight!.away!.backBy = { about: new Date(Date.parse(s.now) + minutes * 60000).toISOString(), by, nm, mayBeEarlier: false }; return built(s).sentence!; };
  assert.equal(time(3.01).tone, 'plain');
  assert.equal(time(2.99).tone, 'caution');
  assert.equal(time(0.5, 'atc').text, 'Next ATC in under 1 min. Come back.');
  assert.equal(time(0, 'topOfDescent', 0).text, 'Your aircraft has started down. Come back.');
});

test('risk 3: where neither the descent nor the next ATC is known, that is said, with why', () => {
  const both = built(awayViews.untold()[0]).sentence!;
  assert.deepEqual([both.tone, both.text], ['caution', "wayPoint doesn't know when to call you back."]);
  assert.equal(both.second, "Top of descent and next ATC: not known. The aircraft is more than 50 NM from the planned route. No connection to the network.");
  // One of them still calls the pilot; the other is in the list.
  const list = (m: Built) => m.list.rows.map((r) => `${r.label}: ${r.text}`).join(' | '), descent = built(awayOthers.untoldDescent()[0]), atc = built(awayOthers.untoldAtc()[0]);
  assert.deepEqual([descent.sentence!.text, atc.sentence!.text], ['You are away. wayPoint watches the flight and calls you.', 'You are away. wayPoint watches the flight and calls you.']);
  assert.match(list(descent), /Top of descent: distance not known\. The aircraft is more than 50 NM/);
  assert.match(list(atc), /Next ATC: not known\. No connection to the network/);
  // It is not covered by a warning on the route.
  const s = awayViews.untold()[0];
  s.flight!.warning = load('vatsim-cruise').flight!.warning;
  assert.equal(built(s).sentence!.text, both.text);
});

test('risk 1: a disconnect that was not saved says so, and what to do in its place', () => {
  const said = (more: Partial<AwayView>) => { const { text, second } = step('askLeave', { notSaved: true, ...more }).sentence!; return [text, second]; };
  const kept = "wayPoint can't save the flight, so it did not disconnect.";
  assert.deepEqual(said({}), [kept, 'If a controller covers you, tell them first. Then disconnect in vPilot.']);
  assert.deepEqual(said({ here: HERE }), [kept, 'Ask Example Control first. Disconnect in vPilot once they agree.']);
});

test('risk 1: who stays off while the client is connected as another flight is told so', () => {
  const m = built(awayViews.stayOffOther()[0]);
  assert.deepEqual([m.sentence!.tone, m.sentence!.text, m.sentence!.second], ['caution', 'vPilot is connected as XAMPLE9, not XAMPLE1.', 'You chose to stay off.']);
  assert.equal(built(awayOthers.stayOffOtherNoPlugin()[0]).sentence!.text, 'VATSIM shows you as XAMPLE9, not XAMPLE1.');
  assert.equal(m.buttons.quiet!.press, 'away.back');
});

test('risk 1: who is off without having chosen it reads what is so and who is online, with the two presses', () => {
  const said = (s: Snapshot) => { const { sentence, buttons } = built(s); return [sentence!.tone, sentence!.text, sentence!.second, buttons.filled?.label, buttons.link?.label]; };
  assert.deepEqual(said(awayOthers.lostAsks()[0]), ['caution', 'You are off VATSIM.', undefined, 'Reconnect', 'Stay off']);
  assert.deepEqual(said(awayOthers.lostHere()[0]), ['caution', 'You are off VATSIM.', 'Example Control is online where you are.', 'Reconnect', 'Stay off']);
  assert.deepEqual(said(awayOthers.lostNotSaved()[0]), ['failed', "wayPoint can't save the flight, so it did not connect.", 'You are still off VATSIM.', 'Reconnect', 'Stay off']);
  // Stepping away by choice has its own words and its mark, and no word of a connection that ended.
  const chosen = built(awayOthers.stationHere()[0]);
  assert.equal(chosen.sentence!.text, 'Example Control is online where you are. Come back.');
  assert.equal(chosen.line.away!.label, 'be back here');
  for (const name of ['lostAsks', 'lostHere', 'unaskedTaken'] as const) assert.equal(built(awayOthers[name]()[0]).line.away, null, name);
});

test('risk 4: that the plan is filed is said only after a long time away, and where the core files without asking', () => {
  const second = (change: Partial<AwayView>, gone: number) => built(at('lookingForPlan', change, { gone })).sentence!.second;
  const files = 'If it is gone, wayPoint files it again in a moment.';
  assert.deepEqual([second({ ifGone: 'files' }, 15), second({ ifGone: 'files', unasked: true }, 93)], [files, files]);
  assert.equal(second({ ifGone: 'files' }, 14), undefined);
  for (const ifGone of ['asks', 'filed', 'byHand', null, undefined] as const) assert.equal(second({ ifGone }, 93), undefined, `${ifGone}`);
});

test('risk 3: a plan that goes first is said in one sentence, and a filing that stops says why and leaves the connect to one press', () => {
  const said = (s: Snapshot) => { const { sentence, buttons } = built(s); return [sentence!.text, sentence!.second, ...[buttons.filled, buttons.quiet, buttons.link].map((b) => b?.label)]; };
  assert.deepEqual(said(awayOthers.filingFirst()[0]), ['wayPoint files your flight plan again, then connects you to VATSIM.', undefined, undefined, undefined, 'Stay away']);
  assert.deepEqual(said(at('filingFirst', { line: 'Sent.' })).slice(0, 2), ['Filing your flight plan again.', 'Sent.']);
  const why = "wayPoint did not file: myVATSIM didn't answer. File it on the form.";
  assert.deepEqual(said(awayOthers.planNotFiled()[0]), ['You are still off VATSIM.', why, 'Look at the form', 'Connect anyway', 'Stay away']);
  assert.deepEqual(said(awayOthers.planFiledLate()[0]), ['You are still off VATSIM.', 'Your flight plan is filed now.', 'Connect now', undefined, 'Stay away']);
  assert.deepEqual(said(at('planNotFiled', { unasked: true })).slice(2), ['Connect anyway', undefined, 'Stay off']);
  const reconnect = (change: Partial<AwayView>) => built(at('away', { unasked: true, ifGone: 'first', ...change })).list.rows.find((r) => r.label === 'Reconnect')!.text;
  assert.equal(reconnect({}), 'wayPoint files your flight plan again, then connects vPilot.');
  assert.equal(reconnect({ noPlugin: true }), 'wayPoint files your flight plan again, then shows what to paste in vPilot.');
});

test('risk 1: an open ask stands beside the time away, and neither takes a press from the other', () => {
  for (const name of ['askedAway', 'askedLeaving', 'askedByHand'] as const) assert.equal(built(awayOthers[name]()[0]).step!.questions!.length, 2, name);
  const m = built(awayViews.asked()[0]), own = m.step!.questions!.find((q) => q.key === 'stage')!, ask = m.step!.questions!.find((q) => q.key === 'submitFiling')!;
  assert.deepEqual([own.filled!.press, own.quiet!.press, own.ways.map((w) => w.press)], ['away.back', 'away.connect', ['away.cancel']]);
  assert.ok(ask.filled || ask.ways.length);
  assert.deepEqual([m.buttons.filled, m.buttons.quiet, m.buttons.link], [null, null, null]);
  assert.equal(m.step!.steps[0].name, 'Look who is online', 'its steps go on under the aircraft');
  assert.deepEqual(built(awayOthers.askedByHand()[0]).step!.questions!.find((q) => q.key === 'stage')!.copies.map((c) => c.copied), ['XAMPLE1', 'XTWN']);
});

test('risk 1: while connected in a time away a controller\'s call has its words, its frequency and its press beside the step', () => {
  for (const step of ['askLeave', 'leaving', 'leaveByHand', 'lookingForPlan', 'planUnread', 'planWaits', 'planChanged', 'planGone', 'planByHand', 'filing', 'filingUnknown', 'back', 'observer', 'coordinate', 'connectedAs'] as const) for (const here of [null, HERE]) {
    const plain = built(at(step, { here })), m = built(called(at(step, { here }))), all = m.step!.questions!, call = all.find((q) => q.key === 'call')!, own = all.find((q) => q.key === 'stage')!;
    assert.equal(all.length, 2, step);
    assert.match(call.sentence.text, /wants to talk to you/, step);
    assert.deepEqual(call.ways.map((w) => w.press), ['atc.clear'], step);
    assert.equal(own.sentence.text, plain.sentence!.text, step);
    assert.deepEqual([own.filled?.press, own.quiet?.press, ...own.ways.map((w) => w.press)].filter(Boolean), [plain.buttons.filled?.press, plain.buttons.quiet?.press, plain.buttons.link?.press].filter(Boolean), step);
    assert.ok(m.calls && !m.atc && m.clear === null, step);
    assert.deepEqual([m.values[0].figure, m.values.filter((v) => v.label === 'Contact on').length], [HERE.frequency, 1], step);
  }
  // The connection ended by itself, and the client is connected as another callsign: the call beside the way back.
  const other = built(called(awayViews.other()[0])), plain = built(awayViews.other()[0]), kept = other.step!.questions!.find((q) => q.key === 'stage')!;
  assert.deepEqual(other.step!.questions!.map((q) => q.key).sort(), ['call', 'stage']);
  assert.equal(kept.sentence.text, plain.sentence!.text);
  assert.deepEqual([kept.filled?.press, kept.quiet?.press, kept.ways[0]?.press], [plain.buttons.filled?.press, plain.buttons.quiet?.press, plain.buttons.link?.press]);
  assert.ok(other.calls && other.clear === null);
  for (const step of ['away', 'taken', 'connectByHand'] as const) {
    const m = built(called(at(step)));
    assert.ok(!m.calls && !m.step!.questions && m.clear, `${step}: off the network nobody can be answered, and the message stays in the list`);
  }
});

test('risk 4: the first press opens the ask and never disconnects', () => {
  for (const name of ['vatsim-taxi-out', 'vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach']) {
    const s = load(name);
    s.flight!.canStepAway = true;
    const ids = Object.values(built(s).buttons).flatMap((b) => (b ? [b.press] : []));
    assert.ok(!ids.includes('away.now'), name);
    assert.ok(name !== 'vatsim-cruise' || ids.includes('away.leave'), name);
  }
  const asked = [...views, ...steps.map((n): [string, Snapshot] => [n, at(n)])].filter(([, s]) => Object.values(built(s).buttons).some((b) => b?.press === 'away.now'));
  assert.ok(asked.length > 0 && asked.every(([, s]) => s.flight!.away!.step === 'askLeave'), 'only the ask disconnects');
  const ask = step('askLeave', { here: HERE });
  assert.deepEqual([ask.sentence!.tag, ask.sentence!.text], ['Your turn', 'Ask Example Control before you leave.']);
  assert.deepEqual([ask.values[0].label, ask.values[0].figure], ['Contact on', HERE.frequency]);
});

test('risk 5: a step has one filled button at most, and what waits for the pilot is not at work', () => {
  for (const [name, s] of views) {
    const m = built(s), { filled, quiet, link } = m.buttons;
    if (quiet && s.flight!.away?.step === 'taken') assert.equal(filled!.press, 'away.back', name);
    const ids = [filled, quiet, link].flatMap((b) => (b ? [`${b.press} ${b.label}`] : []));
    assert.equal(new Set(ids).size, ids.length, name);
    assert.equal(m.step?.work ?? false, m.step?.steps.some((x) => x.state === 'work') ?? false, name);
    assert.equal(!!m.step?.moves, !!m.step?.work, `${name}: rings only while the network is asked`);
  }
});

test('risk 6: the plan is checked only once the core says that the pilot is back with it', () => {
  const plan = (m: Built) => m.step?.steps.find((x) => x.name === 'Check the flight plan')?.state;
  for (const [name, s] of [...views, ...steps.map((n): [string, Snapshot] => [n, at(n)])]) {
    const a = s.flight!.away;
    if (!a) continue;
    if (plan(built(s)) === 'done') assert.ok(a.step === 'back' && a.attached, name);
  }
  assert.equal(plan(step('planWaits')), 'work', 'wayPoint keeps looking, the pilot has nothing to do');
  assert.equal(plan(step('planUnread')), 'unknown');
  assert.equal(plan(step('planChanged', { mine: 'a', theirs: 'b' })), 'turn');
  assert.equal(plan(step('planGone', { theirs: 'b' })), 'turn');
  assert.equal(step('cantTellAtc').step!.steps[0].state, 'unknown', 'nothing failed: it is not known');
  assert.equal(plan(step('back', { attached: true })), 'done');
  // Carried on without it: neither the sentence nor a step says that it is there.
  const without = step('back');
  assert.equal(without.sentence!.text, 'Back on VATSIM. Check your squawk.');
  assert.deepEqual(without.step!.steps, []);
});

test('the small steps are those of leaving and of coming back, and filing is one only where the core files', () => {
  const read = (m: Built) => m.step!.steps.map((x) => `${x.name}: ${x.state}`);
  assert.deepEqual(read(step('leaving')), ['Disconnect: work', 'Off VATSIM: toCome']);
  assert.deepEqual(read(step('connecting')), ['Look who is online: done', 'Connect: work', 'Check the flight plan: toCome']);
  assert.deepEqual(read(step('filing')), ['Look who is online: done', 'Connect: done', 'File it again: work', 'Check the flight plan: toCome']);
  for (const n of steps) assert.equal(read(step(n)).some((x) => x.startsWith('File it again')), ['filing', 'filingUnknown', 'filingFirst', 'planNotFiled'].includes(n), n);
  assert.deepEqual(read(step('filingFirst')), ['Look who is online: done', 'File it again: work', 'Connect: toCome', 'Check the flight plan: toCome']);
});

test('E5.13: connected as another flight is a failed connect, and what the client says is said once, over the pilot\'s turn', () => {
  const connect = (m: Built) => m.step!.steps.find((x) => x.name === 'Connect')!;
  assert.equal(connect(step('connectedAs', { observer: 'XAMPLE9' })).state, 'failed');
  const said = step('connectByHand', { line: 'Example line of the core.' });
  assert.deepEqual([connect(said).state, connect(said).words, said.sentence!.second], ['turn', undefined, 'Example line of the core.']);
  assert.equal(connect(step('connectByHand')).state, 'turn');
});

test('E5.7 and E5.8: the squawk is a value or its sign, and by hand the pilot has the values to copy', () => {
  assert.equal(value(step('back', { squawk: '4521' }), 'away.squawk')!.figure, '4521');
  const none = value(step('back'), 'away.squawk')!;
  assert.deepEqual([none.figure, none.state === 'sign' && none.sign], [null, 'ask ATC']);
  for (const n of ['leaveByHand', 'connectByHand', 'planByHand'] as const) assert.equal(step(n).sentence!.tag, 'Your turn', n);
  assert.deepEqual(step('connectByHand').step!.copies.map((c) => [c.name, c.copied]), [['Callsign', 'XAMPLE1'], ['Type', 'XTWN']]);
});

test('E5.10: the part flown offline stays on the line for the rest of the flight', () => {
  const offline = (s: Snapshot) => built(s).line.stretches.filter((x) => x.kind === 'flownOffline');
  const now = built(awayViews.away()[0]);
  assert.equal(offline(awayViews.away()[0]).length, 1);
  assert.equal(offline(awayViews.away()[0])[0].to, now.line.aircraft!.at, 'up to the aircraft');
  const [later] = offline(awayViews.later()[0]);
  assert.ok(later.from < later.to && later.to < built(awayViews.later()[0]).line.aircraft!.at, 'behind it once the pilot is back');
  assert.equal(offline(load('vatsim-cruise')).length, 0);
});

test('risk 7: no sentence has a product of its own: each name is that of the catalogue', () => {
  const words = (s: Snapshot) => { const m = built(s); return JSON.stringify([m.sentence?.text, m.sentence?.second, m.sentence?.tag, m.buttons, m.step, m.net, m.picture.stretches ?? null, m.list.rows.filter((r) => r.wire.startsWith('away.') || r.wire === 'atc.lost')]); };
  // An open ask has the core's own words, and its names are held by the tests of Dispatch.
  const all: [string, Snapshot][] = [...views.filter(([name]) => !name.startsWith('asked')), ...steps.map((n): [string, Snapshot] => [n, at(n, { here: HERE, observer: 'XAMPLE9', mine: 'level 23000', theirs: 'level 25000' })])];
  // The core's own line may name a program; the page's words may not.
  for (const [, s] of all) if (s.flight!.away) { s.flight!.away.line = null; if (s.flight!.away.button) s.flight!.away.button = 'File it myself'; }
  const fixed = /VATSIM|vPilot|SimBrief|Pegasus|vAMSYS/i, before = all.map(([, s]) => words(s));
  assert.ok(before.filter((w) => fixed.test(w)).length >= 30);
  learn(null);
  for (const [name, s] of all) assert.doesNotMatch(words(s), fixed, name);
  // Another network of the flight, with a name of its own.
  const said = wholeCatalogue();
  for (const p of said.plugins) p.name = p.name.replace(/VATSIM/g, 'Example Net').replace(/vPilot/g, 'Example Client').replace(/SimBrief/g, 'Example Planner');
  for (const a of said.page!.about as { name?: string }[]) if (a.name) a.name = a.name.replace(/VATSIM/g, 'Example Net').replace(/vPilot/g, 'Example Client').replace(/SimBrief/g, 'Example Planner');
  learn(said);
  for (const [name, s] of all) assert.doesNotMatch(words(s), fixed, name);
  assert.equal(step('back', { attached: true }).sentence!.text, 'Back on Example Net, plan attached. Check your squawk.');
  assert.equal(step('connectByHand').sentence!.text, 'Connect in Example Client.');
});
