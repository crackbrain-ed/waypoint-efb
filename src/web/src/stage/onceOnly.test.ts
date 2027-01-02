// The check of every scene of the dispatch stage, the flight, a time away and the debrief: one way to press, one time to say.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import type { PlanAsk, Snapshot } from '../state.ts';
import { awayOthers } from '../testing/awayViews.ts';
import { debriefViews, unreadViews } from '../testing/debriefViews.ts';
import { faults, type Seen } from '../testing/onceOnly.ts';
import { wholeCatalogue } from '../testing/plugins.ts';
import { names as core, load, pegasusNames, planNames, startingNames, vamsysNames, vatsimNames } from '../testing/snapshots.ts';
import { calling, droppedOut, stageViews } from '../testing/stageViews.ts';
import { learn, withRole } from '../tools.ts';
import { activities } from '../wire/activities.ts';
import type { StageButton } from './buttons.ts';
import { debriefTop } from './debrief/debrief.ts';
import { reconnect } from './dropped.ts';
import { stageModel, type StageModel } from './model.ts';
import { waysOf, withMenu } from './ways.ts';

learn(wholeCatalogue());
const raw = Object.fromEntries([...new Set([...core, ...vatsimNames, ...vamsysNames, ...pegasusNames, ...startingNames, ...planNames])].map((n) => [n, () => [load(n), false] as [Snapshot, boolean]]));
const scenes: [string, Snapshot, boolean][] = Object.entries({ ...stageViews, awayOthers, raw }).flatMap(([scene, views]) => Object.entries(views as Record<string, () => [Snapshot, boolean]>).map(([view, make]): [string, Snapshot, boolean] => { const [s, lost] = make(); return [`${scene}/${view}`, s, lost]; }));
type Built = Extract<StageModel, { built: true }>;
const there = <T>(all: (T | null | undefined)[]): T[] => all.filter((x) => x !== null && x !== undefined);
const model = (s: Snapshot, lost = false) => stageModel(s, { lost, acts: activities });

export function seenOf(m: Built): Seen {
  const { step, buttons, sentence, clear } = m, asks = step?.questions;
  return {
    said: asks ? asks.flatMap((q) => [q.sentence.text, q.sentence.second]) : [sentence?.text, sentence?.second], steps: step?.steps ?? [],
    presses: there<StageButton>([buttons.filled, buttons.quiet, buttons.link, clear, ...(step?.ways ?? []), ...(asks ?? []).flatMap((q) => [q.filled, q.quiet, ...q.ways])]),
    // Of several questions the page draws only the first filled button as one.
    filled: (buttons.filled ? 1 : 0) + (asks?.some((q) => q.filled) ? 1 : 0), copies: [...(step?.copies ?? []), ...(asks ?? []).flatMap((q) => q.copies)],
  };
}

test('no scene of a flight offers a press twice, says a sentence twice, has two filled buttons, names one that is not there, or offers what the core refuses', () => {
  assert.ok(scenes.length > 150, `${scenes.length} scenes`);
  const wrong = scenes.flatMap(([name, s, lost]) => { const m = model(s, lost); return m.built ? faults(s, seenOf(m)).map((f) => `${name}: ${f}`) : []; });
  assert.deepEqual(wrong, []);
});

test('nor does the debrief, also where it can\'t be read', () => {
  for (const [name, make] of Object.entries({ ...debriefViews, ...unreadViews })) {
    const view = make(), t = debriefTop(view.told, view.debrief, view.own, { lost: false, asked: false, sent: false, unread: 'unread' in view ? view.unread : null, maps: activities })!;
    const { filled, quiet, link } = t.buttons, asks = t.questions, own = view.own ? there<StageButton>([filled, quiet, link]) : [], theirs = asks?.flatMap((q) => q.presses) ?? [];
    assert.deepEqual(faults(view.told, {
      said: asks ? asks.flatMap((q) => [q.sentence.text, q.sentence.second]) : [t.sentence?.text, t.sentence?.second], steps: t.steps?.steps ?? [], presses: [...own, ...theirs], filled: (filled ? 1 : 0) + theirs.filter((b) => b.kind === 'filled').length,
    }), [], name);
    // Done never stands out while something is asked of the pilot.
    if (t.open.length && t.act && t.steps?.steps.some((x) => x.state === 'turn' || x.state === 'stopped')) assert.notEqual(filled?.press, 'deb.done', name);
  }
});

test('the check finds each of them', () => {
  const s = load('vatsim-cruise'), b = (press: string, label: string, args = {}): StageButton => ({ press, label, icon: null, args, disabled: false }), none: Seen = { said: [], steps: [], presses: [], filled: 0 };
  const of = (more: Partial<Seen>) => faults(s, { ...none, ...more });
  assert.deepEqual(of({ presses: [b('dis.read', 'A'), b('dis.read', 'B')] }), ['two buttons press dis.read {}']);
  assert.deepEqual(of({ said: ['One. Two.'], steps: [{ name: 'Two' }] }), ['said twice: Two']);
  assert.deepEqual(of({ filled: 2 }), ['2 filled buttons']);
  assert.deepEqual(of({ said: ['Press Try again: it looks.'] }), ["names a button that isn't there: Try again"]);
  assert.deepEqual(of({ said: ['Press Try again: it looks.'], presses: [b('dis.retry', 'Try again')] }), []);
  assert.match(of({ presses: [b('away.back', "I'm back")] })[0], /is not taken/);
  assert.match(of({ presses: [b('dis.done', 'Done', { ask: 'connect' })] })[0], /not open/);
});

/** Every ask of the booking and the plan, as the core sends it (PinnedAskPressesTests). */
const asked = (JSON.parse(readFileSync(new URL('../../../../tests/fixtures/pin/plan-asks.json', import.meta.url), 'utf8')) as { airline: boolean; plannerOff: boolean; read: string; message: string | null; at: string | null; ask: Partial<PlanAsk> }[]);
test('in every state of the booking and the plan the right button is filled, and a sentence names only buttons that are there, and not that one', () => {
  const wrong = new Set<string>();
  let full = 0;
  for (const { airline, plannerOff, read, message, at, ask } of asked) {
    const s = load(airline ? 'vamsys-window-stopped' : 'plan-window-working'), f = s.flight!, its = f.asks!.find((a) => a.state === 'current')!;
    f.asks = [{ id: 'makePlan', state: 'current', raisedAt: its.raisedAt, kind: 'seen', ...(at && { activity: { at, since: s.now } }), ...ask } as PlanAsk];
    delete f.steps;
    f.planRead = { ...f.planRead!, state: read, message } as typeof f.planRead;
    if (plannerOff) s.plugins = s.plugins!.map((p) => (p.id === withRole('planner') ? { ...p, on: false } : p));
    const m = model(s) as Built, seen = seenOf(m), said = seen.said.filter(Boolean).join(' '), filled = m.buttons.filled ?? m.step?.questions?.find((q) => q.filled)?.filled;
    const mine = !!ask.offers && `${ask.title} ${ask.line}`.includes('?'), late = ask.title!.startsWith('Booked') && at === 'noPlanYet' && !plannerOff;
    const want = mine ? 'Use this plan' : ask.open ?? (at === 'noticesFirst' ? 'Open vAMSYS' : airline && ask.canRetry ? 'Try again' : late ? 'Read plan again' : airline ? "I've booked it" : "I've generated it");
    if (filled && (filled.press === 'dis.retry' ? 'Try again' : filled.label) !== want) wrong.add(`fills "${filled.label}", not "${want}": ${said}`);
    if (filled) full++;
    if ((said.match(/once you say|Nothing is read until/g) ?? []).length > 1) wrong.add(`tells twice what it waits for: ${said}`);
    const own = said.includes('once you say') && !ask.line!.includes('once you say');
    if (own && !/^I've /.test(want) || plannerOff && /wayPoint reads (the plan|it) once/.test(said)) wrong.add(`waits for a word that is not asked for: ${said}`);
    for (const fault of faults(s, { ...seen, copies: [] })) wrong.add(`${fault} | ${said}`);
    if (filled && new RegExp(`\\b[Pp]ress ${filled.label}\\b`).test(said)) wrong.add(`names its filled button: ${said} [${filled.label}]`);
  }
  assert.ok(full > 500, `${full} filled of ${asked.length} asks`);
  assert.deepEqual([...wrong], []);
});

test('a sentence that tells what a press does names the button that does it', () => {
  const wrong: string[] = [];
  let told = 0;
  const [telling] = stageViews.dispatch.notPressed();
  telling.flight!.asks!.find((a) => a.state === 'current')!.line = 'The page changed, so wayPoint did not press. Press Try again: wayPoint looks for a booking first.';
  for (const [name, s, lost] of [...scenes, ['telling', telling, false] as const]) {
    const m = model(s, lost);
    if (!m.built) continue;
    const seen = seenOf(m), all = [...seen.said, ...seen.steps.map((x) => x.words)].filter((t) => !!t).join(' ');
    for (const ask of s.flight?.asks ?? []) for (const [whole, , does] of ask.line.matchAll(/Press ([^.:]+): ([^.]+\.)/g)) {
      if (!all.toLowerCase().includes(does.toLowerCase())) continue;
      told++;
      if (!all.includes(whole)) wrong.push(`${name}: ${does}`);
    }
  }
  assert.deepEqual(wrong, []);
  assert.ok(told > 0, `${told} told`);
});

// ---- V1-R1: what a state lost it can still do

test('an older core asks for the press of the plan that is there: it is filled too', () => {
  const [s] = stageViews.dispatch.planOffered();
  Object.assign(s.flight!.asks!.find((a) => a.state === 'current')!, { line: "XEXA to XEXB, made 07:50Z. If it is your booking's, press Use this plan." });
  assert.equal((model(s) as Built).buttons.filled?.label, 'Use this plan');
});

/** What the pilot does in another program, with nothing here to press for it: by the ask, the sim's own having none in the state. A booking that is gone where wayPoint does not book has the link alone. */
const elsewhere = (s: Snapshot): boolean => { if (s.flight!.bookingStanding?.asks) return s.flight!.bookingStanding.presses.every((p) => p === 'goOn'); const ask = s.flight!.asks!.find((a) => a.state === 'current'); return !ask || ask.id === 'loadAtOrigin' || (ask.id === 'connect' && !ask.canRetry && !ask.anyway) || (ask.id === 'submitFiling' && !s.flight!.network?.filing.canOpen); };
test('what is asked before the flight and at its end has exactly one filled button, and what waits, is tried again or has not begun has none', () => {
  let asked = 0, rests = 0;
  for (const [name, s, lost] of scenes.filter(([n]) => !/^(away|awayOthers|missing)\//.test(n))) {
    const m = model(s, lost);
    if (!m.built || !m.step || s.flight?.away) continue;
    const all = (m.step.questions ?? [{ key: 'one', sentence: m.sentence!, filled: m.buttons.filled }]).filter((q) => q.sentence && !['stage', 'call', 'trouble'].includes(q.key));
    for (const { key, sentence, filled } of all) {
      // The warning before the disconnect is nobody's turn: its way to stop it is filled all the same, for it has little time.
      if (key === 'parked') { assert.equal(filled?.press, 'end.stay', name); continue; }
      // Nor is the report of the last flight: its tracker is the first thing to open all the same.
      if (key === 'lastReport') { assert.equal(filled?.press, 'fly.openTracker', name); continue; }
      const turn = sentence.tag === 'Your turn' || sentence.tone === 'failed';
      if (turn && !filled) assert.ok(elsewhere(s), `${name}, ${key}: ${sentence.text}`);
      else assert.equal(!!filled, turn, `${name}, ${key}: ${sentence.text}`);
      if (turn) asked++; else rests++;
    }
  }
  assert.ok(asked > 30 && rests > 20, `${asked} asked, ${rests} at rest`);
});

const ways = (m: Built) => seenOf(m).presses.map((b) => b.press);
test('V1-R1: a step under the line has no press of its own, and one filled button at most stands over it', () => {
  let filled = 0;
  for (const [name, s, lost] of scenes) {
    const m = model(s, lost);
    if (!m.built || !m.step) continue;
    filled += seenOf(m).filled;
    assert.ok(seenOf(m).filled < 2, name);
    for (const x of m.step.steps) assert.ok(!('press' in x), name);
  }
  assert.ok(filled > 20, `${filled} filled`);
});

test('V1-R1: while a controller waits, and without the sim, leaving the network is one press further, and answering or coming back stands', () => {
  for (const [scene, view] of [['atc', 'call'], ['missing', 'nosim'], ['missing', 'silent']] as const) {
    const [s] = (stageViews[scene] as Record<string, () => [Snapshot, boolean]>)[view](), m = model(s) as Built;
    assert.ok(!ways(m).includes('away.leave'), view);
    assert.ok(m.ways.menu.some((w) => w.press === 'away.leave'), `${view}: it is in the menu of the online state`);
    if (view === 'call') assert.ok(ways(m).includes('atc.clear'));
  }
  // The pilot who is away already can still come back, also then.
  for (const make of [awayOthers.stationHere, stageViews.away.away]) { const [s] = make(); s.sim.state = 'off'; assert.ok(ways(model(s) as Built).includes('away.back')); }
});

test('V1-R1: the merged ask at another airport and the connection lost before the flight keep the way on without them', () => {
  const place = model(stageViews.dispatch.place()[0]) as Built, off = model(stageViews.dispatch.off()[0]) as Built;
  assert.equal(place.step?.questions, undefined);
  assert.deepEqual(ways(place), ['dis.skip']);
  assert.deepEqual([off.step?.questions, off.sentence?.text], [undefined, 'Paste the callsign and the type in vPilot, then press Connect.']);
  assert.deepEqual(ways(off), ['dis.skip']);
  assert.ok(off.list.rows.some((r) => r.label === 'Off VATSIM') && off.net.state === 'lost', 'that it is lost is in the head and in the list');
});

test('V1-R1: the tracker\'s turn has the way there and the pilot\'s own word', () => {
  for (const view of ['refresh', 'startThere', 'otherFlight'] as const) {
    const { buttons: { filled }, step } = model(stageViews.dispatch[view]()[0]) as Built;
    assert.deepEqual([filled?.press, filled?.label, step!.ways[0].press], ['fly.openTracker', 'Open Pegasus', 'dis.done'], view);
  }
});

test('V1-R1: after "I\'ve booked it" it is not offered again, another look or the booking after one stands, and the plan can be read again; where nothing else can be pressed, it stays', () => {
  const BOOKED = "I've booked it", all = (s: Snapshot) => { const m = model(s) as Built; return { filled: m.buttons.filled, labels: seenOf(m).presses.map((b) => b.label), reads: seenOf(m).presses.filter((b) => b.press === 'dis.read').map((b) => b.label) }; };
  // What the core says after that press (PlanFlow.Booking.cs, SaidWords and LookWords): its state, its line, its button, and whether "Try again" is taken.
  const LOOK = 'Look at vAMSYS';
  for (const [at, line, open, canRetry = false] of [
    ['closed', 'You said it is booked. wayPoint books nothing.', LOOK],
    ['cantTell', 'vAMSYS shows no booking. Once you press, wayPoint looks again and books once, if none is there.', 'Book it for me'],
    ['cantTell', 'vAMSYS shows no booking yet, so wayPoint books nothing. Look again in a few minutes.', LOOK],
    ['limited', 'wayPoint opens vAMSYS again at 10:20. wayPoint books nothing.', LOOK],
    ['signedOut', "You're signed out of vAMSYS. Once you are signed in, wayPoint looks for the booking.", 'Sign in to vAMSYS'],
    ['chooseAirline', 'vAMSYS asks which airline. Once it is chosen, wayPoint looks for the booking.', 'Choose the airline'],
    ['robotCheck', 'vAMSYS asks for a security check. Once it is done, wayPoint looks for the booking.', 'Do the security check'],
    ['listUnread', "The flight list was not read, so wayPoint doesn't know if you are booked.", LOOK],
    ['pageChanged', "wayPoint can't read vAMSYS's page, so it doesn't know if you are booked.", LOOK],
    ['noAnswer', "vAMSYS didn't answer.", LOOK],
    ['otherAirline', "vAMSYS is at another airline, so wayPoint can't look and books nothing. Switch to this flight's airline there.", null, true],
  ] as const) {
    const [s] = stageViews.dispatch.bookedSaid(), ask = s.flight!.asks!.find((a) => a.state === 'current')!, waits = at === 'signedOut' || at === 'chooseAirline' || at === 'robotCheck';
    Object.assign(ask, { line, canRetry, title: waits ? 'Looking for your booking' : 'Check your booking in vAMSYS', activity: { ...ask.activity!, at } });
    if (open) ask.open = open; else delete ask.open;
    const { filled, labels, reads } = all(s);
    // Without a look that sees the booking this alone reads the planner: the plan may be there already.
    assert.deepEqual(reads, ['Read plan again'], at);
    assert.ok(!labels.includes(BOOKED), `${at}: ${labels.join(', ')}`);
    assert.equal(filled?.label, open ?? 'Look for the booking', at);
    assert.ok(!filled!.disabled && labels.includes('Skip booking'), at);
    assert.deepEqual(faults(s, seenOf(model(s) as Built)), [], at);
  }
  // The only way on: it stays.
  const [without] = stageViews.dispatch.bookedSaid(), its = without.flight!.asks!.find((a) => a.state === 'current')!;
  Object.assign(its, { line: 'You said it is booked. wayPoint goes on once you say it again.' }); delete its.open;
  assert.equal(all(without).filled?.label, BOOKED);
  assert.equal(all(stageViews.dispatch.bookedNotThere()[0]).filled?.label, BOOKED);
  // With the planner off nothing is read, and the pilot's own word goes on without the plan.
  const [off] = stageViews.dispatch.bookedSaid(); off.plugins = off.plugins!.map((p) => (p.id === withRole('planner') ? { ...p, on: false } : p));
  assert.deepEqual(all(off).reads, [BOOKED]);
  // Before that press it is offered as it was, and with a press of wayPoint's nobody can tell the end of.
  for (const view of ['notPressed', 'looked'] as const) assert.ok(all(stageViews.dispatch[view]()[0]).labels.includes(BOOKED), view);
});

test('a plan that differs is joined with the ask that opens it too, and with none that has more to say', () => {
  const seen = (view: 'planDiffers' | 'planDiffersUnread' | 'bookDiffersSignedOut' | 'bookDiffers', change: (ask: PlanAsk) => void = () => {}) => {
    const [s] = stageViews.dispatch[view](); change(s.flight!.asks!.find((a) => a.state === 'current')!);
    const m = model(s) as Built, qs = m.step?.questions ?? [];
    assert.deepEqual(faults(s, seenOf(m)), [], view);
    return qs.map((q) => ({ said: [q.sentence.text, q.sentence.second].join(' '), presses: there([q.filled, q.quiet, ...q.ways]).map((b) => b.label) }));
  };
  assert.deepEqual(seen('planDiffers'), [], 'one question');
  const unread = seen('planDiffersUnread');
  assert.equal(unread.length, 2);
  assert.match(unread[1].said, /^No answer from SimBrief\./);
  assert.doesNotMatch(unread[0].said, /Open SimBrief/, 'its sentence goes with the button');
  const out = seen('bookDiffersSignedOut');
  assert.equal(out.length, 2);
  assert.match(out[1].said, /^You're signed out of vAMSYS\. Once you are signed in/);
  assert.ok(out[1].presses.includes('Sign in to vAMSYS') && !out.flatMap((q) => q.presses).includes('Open vAMSYS'));
  assert.match(seen('bookDiffersSignedOut', (ask) => Object.assign(ask, { open: 'Do the security check', line: 'vAMSYS asks for a security check. Once it is done, wayPoint looks for the booking.', activity: { ...ask.activity!, at: 'robotCheck' } }))[1].said, /security check/);
  // After a restart no window stands, and that the pilot said it is booked is still told.
  const said = seen('bookDiffers', (ask) => Object.assign(ask, { mayBeBooked: true, title: 'Check your booking in vAMSYS', open: 'Look at vAMSYS', line: "You said it is booked. wayPoint books nothing." }));
  assert.equal(said.length, 2);
  assert.match(said[1].said, /You said it is booked\. wayPoint books nothing\./);
  assert.ok(said[1].presses.includes('Look at vAMSYS') && !said.flatMap((q) => q.presses).includes('Open vAMSYS'));
  assert.equal(seen('planDiffers', (ask) => Object.assign(ask, { stalled: true, title: "The new plan isn't there yet" })).length, 2, 'a plan that is not there says so');
  assert.deepEqual(seen('bookDiffers', (ask) => Object.assign(ask, { open: 'Open vAMSYS', line: 'Press Open vAMSYS.' })), [], 'joined, and the read stands once');
  // Beside the press that books, what both have stands with the ask only, and the way to the site stays with the difference.
  const [differs, books] = seen('bookDiffers');
  assert.ok(differs.presses.includes("Use the plan's airport") && differs.presses.includes('Open vAMSYS') && !differs.presses.includes('Read plan again'), differs.presses.join(', '));
  assert.ok(books.presses.includes('Book it for me') && books.presses.includes("I've booked it"), books.presses.join(', '));
});

test('what is waited for after a press says what comes if nothing does, where the core says so', () => {
  const second = (name: string, change: (s: Snapshot) => void = () => {}) => { const s = load(name as never); change(s); return (model(s) as Built).sentence!.second; };
  assert.equal(second('plan-window-pressed'), 'If none comes, wayPoint says so here.');
  assert.equal(second('vatsim-file-pressed'), "If your plan doesn't show, wayPoint says so here.");
  assert.match(second('vamsys-window-pressed')!, /^Waiting for vAMSYS to show your booking\. If none shows within a minute, wayPoint says so here\./);
  // What the core does not say the page does not add.
  assert.equal(second('plan-window-pressed', (s) => { const ask = s.flight!.asks!.find((a) => a.state === 'current')!; ask.line = ask.line.replace(/ If none.*/, ''); }), undefined);
});

test('the way back to a lost network stands exactly once, on the page or in the menu, in every state of a flight', () => {
  const back = ['net.reconnect', 'away.back'], stages = new Set<string>(), asked = new Set<string>();
  let seen = 0, ended = 0;
  for (const [name, first] of scenes) for (const quiet of [false, true]) for (const call of [false, true]) for (const lost of [false, true]) {
    const s = structuredClone(first);
    // An emergency holds it with everything else that acts.
    if (!s.flight?.network || s.flight.status !== 'open' || s.flight.emergency) continue;
    droppedOut(s);
    s.flight.away!.quiet = quiet;
    if (call) calling(s);
    const m = model(s, lost), at = `${name}${quiet ? ', stays off' : ''}${call ? ', called' : ''}${lost ? ', the core lost' : ''}`;
    if (!m.built) continue;
    const page = seenOf(m).presses.filter((b) => back.includes(b.press)), menu = m.ways.menu.filter((w) => back.includes(w.press));
    if (lost) { assert.ok(menu.length === 0 && page.length <= 1 && page.every((b) => b.disabled), at); continue; }
    assert.equal(page.length + menu.length, 1, `${at}: ${page.length} on the page, ${menu.length} in the menu`);
    assert.ok(page.every((b) => !b.disabled), at);
    seen++;
    stages.add(m.stage);
    if (m.step?.questions) asked.add(m.stage);
  }
  assert.ok(seen > 200 && stages.size >= 7 && asked.size >= 3, `${seen} states of ${[...stages]}, with questions ${[...asked]}`);
  // The debrief has no button for it.
  for (const [name, make] of Object.entries(debriefViews)) for (const quiet of [false, true]) {
    const { told, debrief, own } = make();
    if (!own || !told.flight?.network) continue;
    droppedOut(told);
    told.flight.away!.quiet = quiet;
    const { ways: { menu }, buttons: { filled, quiet: second, link }, questions } = debriefTop(told, debrief, own, { lost: false, asked: false, sent: false, unread: null, maps: activities })!;
    const drawn = there([filled, second, link, ...(questions ?? []).flatMap((q) => q.presses)]).filter((b) => back.includes(b.press));
    assert.deepEqual([drawn.length, menu.filter((x) => back.includes(x.press)).map((x) => x.text)], [0, ['Reconnect']], name);
    ended++;
  }
  assert.ok(ended >= 6, `${ended} of the debrief`);
});

test('a drawing with no button for the way back keeps it in the menu', () => {
  const s = droppedOut(stageViews.cruise.flying()[0]), page = { lost: false }, ways = waysOf(s, page);
  const inMenu = (filled: StageButton | null) => withMenu(s, page, { ways, buttons: { filled, quiet: null, link: null } }).ways.menu.map((w) => w.text);
  assert.deepEqual(inMenu(null), ['Reconnect']);
  assert.deepEqual(inMenu(reconnect(s, page)), []);
});
