// Going back and landing elsewhere, as the page tells it: the one question, whose every value is once the pilot has said it, and what stays.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { GoingKind, Snapshot } from '../state.ts';
import { awayViews } from '../testing/awayViews.ts';
import { AIRPORT, asked, goes, minutes } from '../testing/goingViews.ts';
import { load } from '../testing/snapshots.ts';
import { stageViews } from '../testing/stageViews.ts';
import { moreOf } from './dialogs.ts';
import { footOf } from './foot.ts';
import { changes, watched } from './was.ts';
import { flown, withGoing } from './going.ts';
import { emergency } from '../testing/emergencyViews.ts';
import { signOf } from './emergency.ts';
import { headOf } from './head.ts';
import { stageModel, type StageDrawing } from './model.ts';

Object.assign(globalThis, { __TABLET__: false });
const here = { lost: false }, STAGES = ['vatsim-climb', 'vatsim-cruise', 'vatsim-descent', 'vatsim-approach', 'vatsim-taxi-in'];
const drawn = (s: Snapshot, page = here): StageDrawing => { const m = stageModel(s, page); assert.ok(m.built); return m; };
const value = (d: StageDrawing, wire: string) => d.values.find((v) => v.wire === wire);

test('the question stands in the place of the sentence, with its answers, and the estimate is said to be the booked airport\'s', () => {
  const told = (kind: GoingKind) => { const s = asked(kind), d = drawn(s), { goingAsk: _, ...flight } = s.flight!, without = drawn({ ...s, flight } as Snapshot); return { d, without }; };
  const back = told('back'), other = told('elsewhere');
  assert.deepEqual([back.d.sentence!.text, ...back.d.going!.presses.map((p) => p.label)], ['Going back to XEXA?', 'Yes', 'No']);
  assert.deepEqual([other.d.sentence!.text, ...other.d.going!.presses.map((p) => p.label)], ['Going to another airport?', 'No']);
  assert.deepEqual([back.d.going!.where, other.d.going!.where!.codes, other.d.going!.where!.names], [undefined, ['XEXC', 'XEXD', 'XEXE'], ['Going to XEXC, Example South', 'Going to XEXD, Example North', 'Going to XEXE']]);
  const aside = asked('elsewhere');
  delete aside.flight!.goingAsk!.allAhead;
  assert.deepEqual([other.d, drawn(aside)].map((d) => d.going!.where!.label), ['Airports ahead', 'Airports around']);
  assert.equal(value(back.d, 'air.eta')!.tag!.text, 'XEXB');
  const cruising = drawn((() => { const s = asked('elsewhere', 'vatsim-cruise'); delete s.flight!.warning; return s; })()), down = drawn(asked('elsewhere', 'vatsim-descent'));
  assert.deepEqual([value(cruising, 'air.togo')!.tag!.text, value(cruising, 'air.eta')!.tag!.text, value(down, 'air.run')!.tag!.text.slice(0, 4)], ['XEXB', 'XEXB', 'XEXB']);
  // Nothing else of the page is another one for it.
  for (const { d, without } of [back, other]) assert.deepEqual({ ...d, sentence: null, going: undefined, values: d.values.map(({ tag, ...v }) => (v.wire === 'air.eta' ? v : { ...v, tag })) }, { ...without, sentence: null, going: undefined, values: without.values.map(({ tag, ...v }) => (v.wire === 'air.eta' ? v : { ...v, tag })) });
});

test('one question at a time: whatever else is asked, wrong or silent comes before this one, and it is there once that is over', () => {
  const ask = asked('back').flight!.goingAsk!, first = (s: Snapshot, page = here) => { s.flight!.goingAsk = { ...ask, at: minutes(s, -1) }; return drawn(s, page); };
  const others: [string, Snapshot, { lost: boolean }?][] = [
    ['a warning', stageViews.cruise.flying()[0]], ['a controller\'s call', stageViews.atc.call()[0]], ['a lost connection', stageViews.atc.dropped()[0]], ['a pause', stageViews.cruise.paused()[0]],
    ['the altimeter', stageViews.stages.altimeter()[0]], ['no core', stageViews.cruise.lost()[0], { lost: true }], ...(['leave', 'away', 'taken'] as const).map((v): [string, Snapshot] => [v, awayViews[v]()[0]]),
  ];
  for (const [name, s, page] of others) { const d = first(s, page); assert.equal(d.going, undefined, name); assert.doesNotMatch(d.sentence!.text, /Going/, name); }
  const slewed = asked('back');
  slewed.values.slew = { state: 'ok', value: true, at: slewed.now } as typeof slewed.values.slew;
  assert.equal(drawn(slewed).going, undefined);
  assert.ok(first(load('vatsim-climb')).going);
});

test('a step that stands with a plain sentence is asked first', () => {
  const s = asked('back'), d = drawn(s), { going: _, ...plain } = d;
  assert.ok(withGoing(s, here, plain).going);
  assert.equal(withGoing(s, here, { ...plain, step: drawn(emergency(load('vatsim-climb'))).step }).going, undefined);
});

test('what changes with the airport is no change of a value', () => {
  assert.deepEqual([...changes(watched(load('vatsim-climb')), watched(goes('elsewhere'))).keys()], []);
  const later = goes('elsewhere');
  later.flight!.weather!.arrival!.report!.qnhHpa = 1002;
  assert.deepEqual([...changes(watched(goes('elsewhere')), watched(later))], [['to.qnh', 'was 1009']]);
});

test('nothing is asked where the core asks nothing', () => {
  for (const name of STAGES) assert.equal(drawn(load(name)).going, undefined, name);
});

const footed = (s: Snapshot) => { const m = stageModel(s, here); assert.ok(m.built); return footOf(flown(s), m.stage, m.line, { from: null, to: null }, { from: null, to: null }); };
/** Every text of the page, by where it stands. */
const texts = (s: Snapshot): [string, string][] => {
  const d = drawn(s), rows = (at: string, list: { rows: { label: string; text?: string }[] }) => list.rows.map((r): [string, string] => [`${at}, ${r.label}`, r.text ?? '']);
  return [
    ['sentence', `${d.sentence?.text} ${d.sentence?.second ?? ''}`], ...rows('list', d.list), ...d.values.flatMap((v) => [[v.label, `${v.figure ?? v.sign} ${v.tag?.text ?? ''} ${v.under?.text ?? ''}`] as [string, string], ...rows(v.label, v.more)]),
    ...Object.entries(d.stops).flatMap(([id, list]) => rows(`stop ${id}`, list)), ...d.picture.model.nodes.map((n): [string, string] => [`node ${n.label}`, `${n.time ?? ''} ${n.note ?? ''}`]), ['picture', [d.picture.label, ...d.picture.list].join(', ')],
    ...rows('record', moreOf(s, false).record!), ...footed(s).flatMap((a) => [[`foot ${a.icao}`, `${a.sent} ${a.times.said}`] as [string, string], ...a.cells.map((c): [string, string] => [`foot ${a.icao}`, c.text ?? '']), ...rows(`foot ${a.icao}`, a.list)]),
  ];
};

test('risk 2: after the yes nothing planned for the booked airport stands under the new one\'s name, in any stage', () => {
  for (const kind of ['back', 'elsewhere'] as const) for (const name of STAGES) {
    const s = goes(kind, name), all = texts(s), planned = s.flight!.plan!, where = `${kind}, ${name}`;
    // The runway, the level, the fuel and the times that the plan has for XEXB.
    const ofBooked = all.filter(([, t]) => /XEXB|10:4[37]Z|FL250|3,400|XAAA/.test(t)).filter(([at, t]) => !(name === 'vatsim-cruise' && at === 'Level' && t.startsWith('FL250')));
    assert.deepEqual(ofBooked, [['stop ld, Plan', 'XEXB at 10:43Z'], ['stop on, Plan', 'XEXB at 10:47Z']], where);
    for (const gone of ['air.fuel', 'txi.fuel', 'txi.onb']) assert.equal(value(drawn(s), gone), undefined, `${where}: ${gone}`);
    assert.deepEqual(footed(s).map((a) => a.icao), kind === 'back' ? ['XEXA'] : ['XEXA', 'XEXC'], where);
    // Both are kept, and the flight is still the booked one.
    assert.deepEqual([headOf(flown(s)).from, headOf(flown(s)).to, planned.to, planned.destinationRunway], ['XEXA', 'XEXB', 'XEXB', '34'], where);
  }
});

test('the sentence says where it goes and when it lands, in every stage of the air', () => {
  const says = (kind: GoingKind, name: string, left = 7) => drawn(goes(kind, name, left)).sentence!.text;
  assert.equal(says('back', 'vatsim-climb'), 'Back to XEXA. Landing in about 7 min.');
  assert.equal(says('elsewhere', 'vatsim-cruise', 12), 'To XEXC. Landing in about 12 min.');
  assert.equal(says('back', 'vatsim-descent'), 'Back to XEXA. Landing in about 7 min.');
  assert.equal(says('elsewhere', 'vatsim-approach', 2), 'Approach to runway 16.');
  assert.match(drawn(goes('back')).picture.label, /^The flight from XEXA back to XEXA as one line/);
  assert.equal(says('back', 'vatsim-taxi-in'), 'Taxi to the stand.');
  // Without its place nothing is counted.
  const unplaced = goes('back');
  Object.assign(unplaced.flight!.place!, { toGoNm: null, toGoMinutes: null, landingAbout: null });
  assert.equal(drawn(unplaced).sentence!.text, 'Back to XEXA.');
  assert.equal(drawn(unplaced).line.aircraft.placed, false);
});

test('the line goes on to the new airport: a top that was not reached is not on it, and the aircraft only moves on', () => {
  const ids = (name: string) => drawn(goes('back', name)).line.nodes.map((n) => n.id).filter((id) => id === 'toc' || id === 'tod');
  assert.deepEqual(STAGES.slice(0, 3).map(ids), [[], ['toc'], ['toc', 'tod']]);
  const at = (left: number) => drawn(goes('elsewhere', 'vatsim-cruise', left)).line.aircraft.at;
  assert.ok(at(12) < at(5) && at(5) < at(0) && at(0) <= 12.5);
});

test('risk 3: parked there the end is asked as it was, and the stand has its name', () => {
  const parked = (going: boolean) => {
    const s = goes('elsewhere', 'vatsim-taxi-in'), at = minutes(s, -1), stays = 'Parked at XEXC, not XEXB. The flight stays open until you press End this flight under More. wayPoint sends, disconnects and closes nothing.';
    Object.assign(s.flight!, { staysOpen: stays, keptPlaces: [{ stage: 'onStand', at, name: 'Stand 4', airport: 'XEXC', rollBegan: null }] });
    s.flight!.figures.onBlocksAt = at;
    if (!going) delete s.flight!.goingTo;
    return s;
  };
  const [said, unsaid] = [parked(true), parked(false)].map((s) => ({ d: drawn(s), more: moreOf(s, false) }));
  assert.deepEqual([said.d.sentence, said.d.buttons, said.d.step, said.more.ending], [unsaid.d.sentence, unsaid.d.buttons, unsaid.d.step, unsaid.more.ending]);
  assert.equal(said.d.sentence!.text, 'Parked at XEXC, not XEXB.');
  assert.equal(said.d.line.nodes.find((n) => n.id === 'on')!.note, 'Stand 4');
});

test('"More" can say it unasked in the air, and once it is said the sign in the head has it alone', () => {
  const going = (s: Snapshot, lost = false) => moreOf(s, lost).going;
  assert.deepEqual([going(load('vatsim-cruise'))!.title, going(goes('back'))?.title, going(goes('elsewhere'))?.title], ['Land at another airport', undefined, undefined]);
  assert.deepEqual([going(load('vatsim-taxi-out')), going(load('cruise')), going(load('vatsim-cruise'), true)], [null, null, null]);
  assert.equal(AIRPORT.back, load('vatsim-climb').flight!.plan!.from);
  const sign = (s: Snapshot) => { const x = signOf(s); return x && [x.icon, x.text, x.tone, ...('going' in x ? x.going : x.list).rows.map((r) => `${r.label}: ${r.text}`)]; };
  assert.equal(sign(load('vatsim-climb')), null);
  assert.deepEqual(sign(goes('back')), ['return', 'Going back', 'plain', 'You said it: 10:14Z', 'wayPoint saw: the turn at 10:13Z', 'Plan: XEXB at 10:43Z']);
  assert.deepEqual(sign(goes('elsewhere'))!.slice(0, 5), ['divert', 'Going to XEXC', 'plain', 'You said it: 10:14Z', 'wayPoint saw it: 10:13Z']);
  // It stands as long as the flight goes there; only its presses are for the air.
  const gone = goes('elsewhere');
  gone.sim.state = 'off';
  gone.stage.id = null;
  const air = (s: Snapshot) => { const x = signOf(s); return x && 'going' in x ? [x.text, x.going.rows.length, x.going.air] : null; };
  assert.deepEqual([air(goes('elsewhere')), air(gone), air(goes('elsewhere', 'vatsim-taxi-in'))], [['Going to XEXC', 3, true], ['Going to XEXC', 3, false], ['Going to XEXC', 3, false]]);
  const lead = value(drawn(gone), 'sim.route')!;
  assert.deepEqual([lead.figure, lead.tag!.text], ['XEXA to XEXB', 'plan']);
  gone.flight!.staysOpen = 'Parked at XEXC, not XEXB.';
  assert.equal(air(gone), null);
  const unseen = goes('back');
  unseen.flight!.goingTo!.seenAt = null;
  assert.equal(sign(unseen)!.length, 5);
});

test('an emergency comes first: no question in either view, its sign alone with what was said before in its list, and the way can still be said', () => {
  for (const everything of [undefined, 'example']) {
    const d = drawn(emergency(asked('back')), { ...here, everything } as never);
    assert.deepEqual([d.going, d.sentence!.text, value(d, 'air.eta')?.tag], [undefined, 'Nothing is sent, closed or disconnected.', undefined]);
  }
  const s = emergency(goes('back')), sign = signOf(s)!, near = drawn(s), all = drawn(s, { ...here, everything: 'example' } as never);
  assert.deepEqual([sign.text, 'list' in sign && sign.list.rows.map((r) => `${r.label}: ${r.text}`).at(-1)], ['Emergency', 'Going back: You said it 10:14Z']);
  assert.deepEqual([moreOf(s, false).going!.title, moreOf(emergency(load('vatsim-climb')), false).going!.title], ['Going back', 'Land at another airport']);
  // The nearest airport is told as the nearest, and the whole page has the one the pilot said.
  assert.deepEqual([near.values[0].label, near.values[0].figure, /XEXB/.test(JSON.stringify(near.values))], ['Nearest airport', 'XEXA', false]);
  assert.deepEqual([value(all, 'air.eta')!.figure, value(all, 'air.fuel'), all.picture.label.includes('XEXB')], ['about 10:22', undefined, false]);
});
