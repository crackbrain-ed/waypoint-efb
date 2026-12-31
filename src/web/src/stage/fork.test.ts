// Where a flight leaves its line: what is drawn begins with a fact, the aircraft always goes on to the right, and the same flight looks the same live, after a restart and in the debrief.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { GoingTo, Snapshot } from '../state.ts';
import { storedFlight } from '../storedFlight.ts';
import { debriefViews } from '../testing/debriefViews.ts';
import { goes } from '../testing/goingViews.ts';
import { silence } from '../testing/missingViews.ts';
import { load } from '../testing/snapshots.ts';
import { around, rejected, returned, stageViews } from '../testing/stageViews.ts';
import { live } from '../wire/select.ts';
import { carried, cutsOf, drawnOf, endOfLine, layoutOf, meet, planPaths, track, viewBetween, viewOf, wide, type Box, type LinePicture } from '../ui/line/geometry.ts';
import { drawnAt, type Fork, type Leaves } from './fork.ts';
import { pathOf } from './debrief/path.ts';
import { interruptedOf } from './interrupted.ts';
import { momentOf, remember, stageModel } from './model.ts';
import { pictureOf } from './picture.ts';
import type { LastPlace } from './values.ts';

const SIZES = [[1304, 398], [712, 864], [360, 364]] as const;
const model = (s: Snapshot, last: LastPlace | null = null) => { const m = stageModel(s, { lost: false, last }); assert.ok(m.built); return m; };
const drawn = (s: Snapshot, last: LastPlace | null = null) => model(s, last).picture.model;
const taxi = (part = 'taxiOut', ...ago: number[]): Snapshot => {
  const s = stageViews.stages.taxiOut()[0], f = s.flight!;
  f.figures.offBlocksAt = f.keptPlaces![0].at = new Date(Date.parse(s.now) - 30 * 60000).toISOString();
  Object.assign(f.ground!, { part, since: s.now });
  return ago.length ? rejected(s, ...ago) : s;
};
const later = (s: Snapshot, n: number) => new Date(Date.parse(s.now) + n * 60000).toISOString();
/** So many go-arounds, the last one a moment ago. */
const round = (n: number, s = stageViews.stages.approach()[0]): Snapshot => { around(s); s.flight!.goArounds = Array.from({ length: n }, (_, i) => later(s, (i + 1 - n) * 12)); return s; };
/** Landed at another airport than the booked one, with no word before it. */
const gone = (airport: string): Snapshot => { const s = stageViews.stages.taxiIn()[0]; s.flight!.keptPlaces = [{ stage: 'taxiIn', at: s.flight!.figures.landedAt, name: 'Runway 16', airport, rollBegan: null }]; Object.assign(s.flight!.place!, { toGoNm: 120 }); return s; };
const ids = (p: Pick<LinePicture, 'nodes'>) => p.nodes.map((n) => n.id);
/** What a page of this width draws: no two boxes meet, and each stop stands once. */
function layouts(p: ReturnType<typeof drawn>) {
  return SIZES.map(([width, height]) => {
    const now = drawnOf(p), all = layoutOf(p, now, viewOf(p, now, { width, height, edge: width < 600 ? 18 : 40 }));
    all.taken.forEach((a, i) => all.taken.slice(i + 1).forEach((b) => assert.ok(!(a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom), `names meet at ${width}`)));
    assert.ok(!all.stops.some((x) => x.faint && x.look === 'words'), 'a stop of the plan has its mark');
    return all.stops.filter((x) => x.look !== 'dot').map((x) => x.stop.id);
  });
}

test('the places that are drawn rise with the places of the flight, whatever it left its line for', () => {
  const airs: Leaves['kind'][][] = [[], ['around'], ['back'], ['around', 'around', 'around'], ['around', 'elsewhere'], ['elsewhere', 'around']];
  for (const base of [0, 5.4]) for (const n of [0, 1, 2, 5]) for (const kinds of airs) {
    const at = kinds.map((k, i) => (i ? 12.5 - 0.9 / 2 ** i : k === 'around' ? 11.6 : 3.4)), on = drawnAt({ base, rejected: Array(n).fill(''), stand: null, plan: [], air: kinds.map((kind, i) => ({ kind, at: at[i], time: null })) } as Fork), all = Array.from({ length: 180 }, (_, i) => on(i / 10 - 2));
    assert.ok(all.every((x, i) => i === 0 || x > all[i - 1]), `${n} rejected, ${kinds}`);
  }
});

test('from the taxi over two rejected take-offs into the air the aircraft goes on to the right, and nothing is ahead of the newest reading', () => {
  const steps: [string, Snapshot][] = [
    ['taxi', taxi()], ['roll', taxi('takeOffRoll')], ['rejected', taxi('taxiOut', 0)], ['lined up again', taxi('linedUp', 5)], ['roll again', taxi('takeOffRoll', 5)],
    ['rejected again', taxi('taxiOut', 6, 0)], ['the third roll', taxi('takeOffRoll', 9, 3)], ['airborne', rejected(stageViews.stages.climb()[0], ...[14, 9].map((m) => m + 20))],
  ];
  let last: LastPlace | null = null, at = -Infinity, was: string | null = null;
  for (const [name, s] of steps) {
    s.flight!.id = 'one';
    if (name === 'airborne') s.flight!.figures.offBlocksAt = new Date(Date.parse(s.now) - 60 * 60000).toISOString();
    const m = model(s, last), now = m.picture.model.aircraft.at, moment = momentOf(s, m.stage, m.line)!.stage;
    assert.ok(now >= at, `${name}: ${now} after ${at}`);
    if (/rejected/.test(name)) assert.ok(moment !== was && now > at, `${name} is a move`);
    // Drawn anew, as after a restart, it stands where it stood.
    assert.equal(drawn(s).aircraft.at, now, name);
    [last, at, was] = [remember(s, m, last), now, moment];
  }
});

test('going on along the runway and leaving it by another taxiway before the way to a stand is still one rejected take-off', () => {
  let last: LastPlace | null = null, at = -Infinity;
  for (const [minutes, part] of [[0, 'taxiOut'], [2, 'taxiOut'], [4, 'taxiOut'], [7, 'taxiOut'], [9, 'stand']] as const) {
    const s = part === 'stand' ? returned(stageViews.stages.loaded()[0]) : taxi(part, minutes);
    s.flight!.id = 'one';
    const m = model(s, last), p = m.picture.model;
    assert.deepEqual(ids(p).filter((id) => /rejected|^to$/.test(id)), ['rejected1'], `after ${minutes} minutes`);
    assert.ok(p.left && p.aircraft.at >= at, `after ${minutes} minutes: ${p.aircraft.at}`);
    [last, at] = [remember(s, m, last), p.aircraft.at];
  }
});

test('a branch begins with the rejection: before it, with a flight that has none and from an older core there is no other line', () => {
  for (const s of [taxi(), taxi('takeOffRoll'), taxi('linedUp'), stageViews.stages.climb()[0]]) {
    const p = model(s);
    assert.ok(!p.picture.model.left && !ids(p.picture.model).some((id) => /rejected|stand/.test(id)));
    assert.doesNotMatch(p.picture.label, /after/);
  }
});

test('rejected, the plan stays faint beside it, nobody knows what comes, and with the next take-off it is gone', () => {
  const now = drawn(taxi('taxiOut', 0)), again = drawn(taxi('linedUp', 5)), { left } = now;
  assert.deepEqual(ids(now), ['gateOut', 'off', 'taxiOut', 'rejected1']);
  assert.deepEqual(left!.nodes.map((n) => [n.id, n.time]), [['left-toc', null], ['left-tod', null], ['left-ld', null], ['left-on', null]]);
  assert.equal(left!.from, now.nodes.at(-1)!.at);
  assert.deepEqual(now.stretches.map((s) => s.kind), ['flown', 'aheadUnknown']);
  assert.deepEqual([again.left ?? null, ids(again)], [null, ['gateOut', 'off', 'taxiOut', 'rejected1', 'to', 'toc', 'tod', 'ld', 'taxiIn', 'on']]);
  const bare = taxi('taxiOut', 0);
  bare.flight!.plan = null;
  assert.ok(!drawn(bare).left, 'without a plan nothing of it stays');
});

test('back at a stand the line ends there with its name, and no landing and no On blocks are told, live, after a restart and in the debrief', () => {
  const live = drawn(returned(stageViews.stages.loaded()[0])), d = debriefViews.returned(), whole = pathOf(storedFlight(d.told, d.debrief), d.debrief, false), after = pictureOf(whole, { from: 'XEXA', to: 'XEXB' }, null).model;
  for (const p of [live, after]) {
    assert.ok(p.heights.every(([, h]) => h === 0), 'it never left the ground');
    assert.deepEqual(p.nodes.map((n) => [n.id, n.label, n.time === null]), [['gateOut', 'Parking 25', true], ['off', 'Off blocks', false], ['taxiOut', 'Taxi out', true], ['rejected1', 'Rejected', false], ['stand', 'Parking 12', true]]);
    assert.deepEqual([p.aircraft.at, p.nodes.at(-1)!.at, !!p.left], [p.nodes.at(-1)!.at, 6.4 - 2, true]);
  }
  const s = returned(stageViews.stages.loaded()[0]);
  s.flight!.keptPlaces!.pop();
  delete s.flight!.airportPlace;
  assert.equal(drawn(s).nodes.at(-1)!.label, 'Parked', 'a stand that was not read has no name');
});

test('leaving that stand is a line of its own that begins there, and the aircraft does not go back', () => {
  const s = returned(stageViews.stages.loaded()[0]), before = drawn(s), out = taxi('pushback', 20);
  out.flight!.figures.offBlocksAt = new Date(Date.parse(out.now) - 60000).toISOString();
  out.flight!.keptPlaces = [{ ...out.flight!.keptPlaces![0], at: new Date(Date.parse(out.now) - 40 * 60000).toISOString() }, { stage: 'taxiOut', at: out.flight!.figures.offBlocksAt, name: 'Parking 12', airport: 'XEXA', rollBegan: null }];
  const now = drawn(out);
  assert.deepEqual([ids(now).filter((id) => /rejected|stand/.test(id)), now.nodes[0].label, now.left ?? null], [[], 'Parking 12', null]);
  assert.ok(Math.abs(now.nodes[0].at - before.aircraft.at) < 1e-9 && now.aircraft.at > before.aircraft.at);
});

test('a flight that was flown after a rejection has it on its line in the debrief and in the Logbook, between Taxi out and the take-off', () => {
  const { told, debrief } = debriefViews.rejected();
  for (const s of [told, storedFlight(told, debrief)]) {
    const p = pictureOf(pathOf(s, debrief, false), { from: 'XEXA', to: 'XEXB' }, null);
    assert.deepEqual(ids(p.model).slice(-8), ['off', 'taxiOut', 'rejected1', 'to', 'toc', 'tod', 'ld', 'taxiIn', 'on'].slice(-8));
    assert.ok(!p.model.left && p.model.aircraft.at === p.model.nodes.at(-1)!.at);
    assert.match(p.label, /after a rejected take-off$/);
  }
});

test('a silent sim holds the aircraft on its branch, and a place kept before the rejection does not count', () => {
  const s = taxi('taxiOut', 2), m = model(s), last = remember(s, m, null)!, at = m.picture.model.aircraft.at;
  delete s.flight!.ground;
  delete s.flight!.rejected;
  silence(s);
  assert.equal(drawn(s, last).aircraft.at, at);
  assert.equal(drawn(taxi('taxiOut', 0), { flight: s.flight!.id, at: 2 }).aircraft.at, drawn(taxi('taxiOut', 0)).aircraft.at);
});

test('at every width the names stand clear of each other, the last fork and the stand have theirs, with many rejections too', () => {
  for (const [s, own] of [[taxi('taxiOut', 0), 'rejected1'], [taxi('taxiOut', 9, 5, 0), 'rejected3'], [taxi('linedUp', 9, 5), 'to'], [returned(stageViews.stages.loaded()[0]), 'stand']] as const)
    layouts(drawn(s)).forEach((said, i) => assert.ok(said.includes(own), `${own} at ${SIZES[i][0]}`));
});

test('the label says once what the branch is', () => {
  const label = (s: Snapshot) => model(s).picture.label;
  assert.match(label(taxi('taxiOut', 0)), /as one line, after a rejected take-off,/);
  assert.match(label(taxi('linedUp', 9, 4)), /as one line, after 2 rejected take-offs,/);
  assert.match(label(goes('back')), /^The flight from XEXA back to XEXA as one line, [^,]*NM to go$/);
  assert.match(label(goes('elsewhere')), /to XEXC as one line, diverted, /);
  assert.match(label(round(1)), /as one line, after a go-around/);
  assert.match(label(gone('XEXA')), /to XEXB as one line, turned back to XEXA/);
});

test('going elsewhere begins with the word of the pilot, and after an undo the line is the booked one', () => {
  for (const kind of ['back', 'elsewhere'] as const) {
    const yes = goes(kind), asks = goes(kind), booked = drawn(stageViews.stages.climb()[0]);
    Object.assign(asks.flight!, { goingAsk: { kind, airport: 'XEXA', name: null, at: later(asks, -1), answers: ['yes', 'no'] }, goingTo: undefined });
    assert.ok(!drawn(asks).left && !drawn(asks).branches?.length && !ids(drawn(asks)).includes('turn') && ids(drawn(asks)).join() === ids(booked).join(), 'the question draws nothing');
    const p = drawn(yes), turn = p.nodes.find((n) => n.id === 'turn')!;
    assert.deepEqual([turn.label, turn.time, turn.at], [kind === 'back' ? 'Turned back' : 'Diverted', '10:14Z', p.branches![0].at]);
    assert.equal(p.nodes.find((n) => n.id === 'ld')!.note, kind === 'back' ? 'XEXA' : 'XEXC');
    // What was planned stays with the booked airport, and no time of it.
    assert.deepEqual(p.left!.nodes.filter((n) => n.note || n.time).map((n) => [n.id, n.note, n.time]), [['left-ld', 'XEXB', null]]);
    assert.ok(p.aircraft.at > turn.at);
  }
});

test('landed at another airport without a word: the branch is there with the landing, without a time, and an airport that was not read draws none', () => {
  const back = drawn(gone('XEXA')), other = drawn(gone('XEXC')), unread = gone('XEXC');
  assert.deepEqual([back, other].map((p) => p.nodes.find((n) => n.id === 'turn')!).map((n) => [n.label, n.time]), [['Turned back', null], ['Diverted', null]]);
  Object.assign(unread.flight!.keptPlaces![0], { airport: null });
  delete unread.flight!.airportPlace;
  for (const s of [unread, gone('XEXB')]) assert.ok(!ids(drawn(s)).includes('turn') && !drawn(s).left);
  const near = gone('XEXC');
  Object.assign(near.flight!.place!, { toGoNm: 1.4 });
  assert.ok(!ids(drawn(near)).includes('turn'), 'at the booked airport it has arrived, whatever the ground is called');
  Object.assign(near.flight!.place!, { toGoNm: null });
  assert.ok(!ids(drawn(near)).includes('turn'), 'an airport of another name alone is no branch');
  assert.ok(back.aircraft.at >= drawn(stageViews.stages.taxiIn()[0]).aircraft.at, 'the landing is not a step back');
});

test('parked elsewhere without a word, the airport is the one its stand was read at', () => {
  const s = load('on-stand'), at = (airport: string) => { s.flight!.keptPlaces = [{ stage: 'onStand', at: s.flight!.figures.onBlocksAt, name: 'Stand 12', airport, rollBegan: null }]; return pictureOf(pathOf(s, null, false), { from: 'XEXA', to: 'XEXB' }, null).model.nodes; };
  Object.assign(s.flight!, { staysOpen: 'elsewhere' });
  const turn = at('XEXC').find((n) => n.id === 'turn');
  assert.deepEqual([turn?.label, turn?.time, at('XEXC').find((n) => n.id === 'ld')!.note, at('XEXA').find((n) => n.id === 'turn')?.label], ['Diverted', null, 'XEXC', 'Turned back']);
  assert.ok(!at('XEXB').some((n) => n.id === 'turn'));
});

test('each go-around is a short branch, and with the landing the first approach goes', () => {
  for (const n of [1, 2, 4]) {
    const p = drawn(round(n)), down = stageViews.stages.taxiIn()[0];
    assert.ok(p.branches!.every(({ at }, i, all) => i === 0 || at >= all[i - 1].at + 1), 'each has its own place');
    down.flight!.goArounds = round(n).flight!.goArounds;
    assert.deepEqual([p.branches!.length, p.left!.from, p.left!.nodes.map((x) => x.id)], [n, p.branches!.at(-1)!.at, ['left-ld']]);
    assert.ok(!drawn(down).left && ids(drawn(down)).includes(`around${n}`) && drawn(down).aircraft.at > p.aircraft.at);
  }
  const old = round(1);
  delete old.flight!.goArounds;
  assert.ok(!drawn(old).branches?.length && !drawn(old).left, 'a core that does not tell them has no branch');
  const unseen = round(1);
  unseen.flight!.goArounds = [null];
  assert.equal(drawn(unseen).nodes.find((x) => x.id === 'around1')!.time, null);
});

test('in the air too the aircraft goes on to the right: a yes, the way there, the landing and the taxi, a go-around and a diversion', () => {
  const cruise = (left: number, after: number) => { const s = goes('elsewhere', 'vatsim-cruise', left); s.flight!.goingTo!.saidAt = s.now; s.now = s.sim.lastSampleAt = later(s, after); return s; };
  const landed = (change: (f: NonNullable<Snapshot['flight']>) => void) => { const s = stageViews.stages.taxiIn()[0]; change(s.flight!); return s; };
  const second = goes('elsewhere', 'vatsim-approach', 6), said = second.flight!.goingTo!;
  second.flight!.goArounds = [later(second, -8)];
  const flights: Record<string, Snapshot[]> = {
    diverted: [stageViews.cruise.flying()[0], cruise(12, 0), cruise(8, 4), cruise(1, 11), landed((f) => { const was = cruise(1, 11).flight!; Object.assign(f, { goingTo: was.goingTo, stages: was.stages }); })],
    back: [stageViews.stages.climb()[0], goes('back')], 'late word': [stageViews.stages.approach()[0], goes('back', 'vatsim-approach', 9)],
    around: [stageViews.stages.approach()[0], round(1), round(2), landed((f) => { f.goArounds = round(2).flight!.goArounds; })],
    both: [stageViews.stages.approach()[0], round(1), second, landed((f) => Object.assign(f, { goArounds: second.flight!.goArounds, goingTo: said }))],
    unsaid: [stageViews.stages.approach()[0], stageViews.stages.taxiIn()[0], gone('XEXC')],
  };
  for (const [name, all] of Object.entries(flights)) {
    let last: LastPlace | null = null, at = -Infinity;
    all.forEach((s, i) => {
      s.flight!.id = name;
      const m = model(s, last), p = m.picture.model;
      assert.ok(p.aircraft.at >= at, `${name} ${i}: ${p.aircraft.at} after ${at}`);
      if (m.stage !== 'taxiIn') assert.ok(p.aircraft.at < p.nodes.find((n) => n.id === 'ld')!.at, `${name} ${i}: not landed`);
      [last, at] = [remember(s, m, last), p.aircraft.at];
    });
  }
});

test('where the aircraft was drawn before the flight went elsewhere it is not taken back from, and not over the landing', () => {
  const far = stageViews.cruise.flying()[0], yes = goes('back', 'vatsim-cruise');
  Object.assign(far.flight!.place!, { todMinutes: 0.1 });
  const before = model(far), was = before.picture.model.aircraft.at, kept = remember(far, before, null);
  assert.ok(drawn(yes).aircraft.at < was && drawn(yes, kept).aircraft.at === was, `${was}`);
  const s = goes('back', 'vatsim-cruise'), told = drawn(s), land = told.nodes.find((n) => n.id === 'ld')!.at, from = (was: number) => drawn(s, { flight: s.flight!.id, at: 8, drawn: was }).aircraft.at;
  assert.equal(from(told.aircraft.at + 0.3), told.aircraft.at + 0.3);
  assert.ok(from(land + 5) < land && from(land + 5) > told.aircraft.at);
});

test('without its place the aircraft on a branch is held where it was, and is not said to be there', () => {
  const s = goes('back'), m = model(s), last = remember(s, m, null);
  Object.assign(s.flight!.place!, { toGoNm: null, toGoMinutes: null, landingAbout: null });
  const held = drawn(s, last);
  assert.deepEqual([held.aircraft.at, held.aircraft.placed, held.aircraft.dim], [m.picture.model.aircraft.at, false, true]);
  const again = round(1);
  again.flight!.goArounds = [later(again, -4)];
  const then = model(again), kept = remember(again, then, null);
  Object.assign(again.flight!, { place: null });
  assert.deepEqual([drawn(again, kept).aircraft.at, model(again, kept).line.aircraft.at, drawn(again, kept).aircraft.placed], [then.picture.model.aircraft.at, then.line.aircraft.at, false]);
});

test('a flight that went elsewhere looks in the debrief as it did live, and its planned line stays; after a go-around it does not', () => {
  for (const [view, id, stays] of [['back', 'turn', true], ['elsewhere', 'turn', true], ['around', 'around1', false]] as const) {
    const { told, debrief } = debriefViews[view](), [own, stored] = [debriefViews[view]().own ? told : storedFlight(told, debrief), storedFlight(told, debrief)].map((s) => pictureOf(pathOf(s, debrief, false), { from: 'XEXA', to: 'XEXB' }, null));
    assert.deepEqual(own.model.nodes, stored.model.nodes);
    assert.deepEqual([ids(own.model).includes(id), !!own.model.left, own.model.nodes.some((n) => n.id === 'tod' && stays)], [true, stays, false]);
    assert.equal(own.model.aircraft.at, own.model.nodes.at(-1)!.at);
    if (!stays) continue;
    assert.ok(!own.model.nodes.some((n) => n.id === 'ld' && n.note === 'XEXB'));
    assert.ok(own.model.left!.nodes.at(-1)!.at > own.model.nodes.at(-1)!.at, 'no two landings on one line');
    const live = stageViews.stages.taxiIn()[0], { figures } = debrief;
    Object.assign(live.flight!, { goingTo: debrief.goingTo, figures, plan: { ...live.flight!.plan, times: debrief.plan!.times }, stages: [{ id: 'cruise', at: debrief.topOfClimbAt, repeat: false }] });
    assert.ok(Math.abs(drawn(live).nodes.find((n) => n.id === 'turn')!.at - own.model.nodes.find((n) => n.id === 'turn')!.at) < 1e-6);
    layouts(own.model);
  }
});

test('what stays of the plan, and each branch, stand clear of every stop, name and aircraft, at every width', () => {
  const debrief = (name: 'returned' | 'back' | 'elsewhere' | 'around' | 'rejected, parked') => { const { told, debrief: d } = debriefViews[name](); return pictureOf(pathOf(storedFlight(told, d), d, false), { from: 'XEXA', to: 'XEXB' }, null).model; };
  const all = goes('elsewhere', 'vatsim-approach', 6), down = stageViews.stages.taxiIn()[0];
  Object.assign(rejected(all, 60).flight!, { goArounds: [later(all, -8)] });
  Object.assign(down.flight!, { goingTo: goes('elsewhere', 'vatsim-cruise').flight!.goingTo });
  const pictures: Record<string, ReturnType<typeof drawn>> = {
    rejected: drawn(taxi('taxiOut', 0)), twice: drawn(taxi('taxiOut', 9, 0)), returned: drawn(returned(stageViews.stages.loaded()[0])), around: drawn(round(1)), 'around twice': drawn(round(2)), ...Object.fromEntries((['climb', 'descent', 'approach'] as const).flatMap((stage) => [1, 2].flatMap((n) => [0, 2, 8, 30, 90].map((ago) => { const s = round(n, stageViews.stages[stage]()[0]); s.flight!.goArounds = s.flight!.goArounds!.map((at) => new Date(Date.parse(at) - ago * 60000).toISOString()); return [`around in ${stage}, ${n}, ${ago} min`, drawn(s)]; })))), all: drawn(all),
    back: drawn(goes('back')), 'back, late': drawn(goes('back', 'vatsim-approach', 9)), 'back in descent': drawn(goes('back', 'vatsim-descent')), elsewhere: drawn(goes('elsewhere', 'vatsim-cruise', 12)), 'taxi in': drawn(down), 'unsaid, back': drawn(gone('XEXA')), unsaid: drawn(gone('XEXC')),
    ...Object.fromEntries((['returned', 'back', 'elsewhere', 'around', 'rejected, parked'] as const).map((name) => [`debrief, ${name}`, debrief(name)])),
  };
  const wrong: string[] = [];
  for (const [name, told] of Object.entries(pictures)) for (const [width, height] of [[1304, 398], [1192, 384], [712, 864], [360, 250], [390, 300]]) {
    const p = { ...told, nodes: endOfLine(told.nodes, width < 600 && told.camera.part === 'whole').nodes }, now = drawnOf(p), v = viewOf(p, now, { width, height, edge: width < 600 ? 18 : 40 }), all = layoutOf(p, now, v), { stops, aircraft, plan } = all, taken = cutsOf(all, v, v, aircraft), first = Math.min(p.left?.from ?? Infinity, ...(p.branches ?? []).map((b) => b.at));
    const at = (d: string) => [...d.matchAll(/[ML]([\d.-]+) ([\d.-]+)/g)].map((m) => ({ x: +m[1], y: +m[2] })), hits = (points: { x: number; y: number }[], b: Box) => points.some(({ x, y }) => x > b.left && x < b.right && y > b.top && y < b.bottom);
    const words = (s: typeof stops[number]): Box => { const half = Math.max(wide(s.stop.label), wide(s.last)) / 2; return { left: s.wordsX - half, right: s.wordsX + half, top: s.wordY - 11, bottom: (s.last ? s.timeY : s.wordY) + 3 }; }, mark = (s: typeof stops[number]): Box => { const r = s.look === 'dot' ? 5 : 14; return { left: s.x - r, right: s.x + r, top: s.y - r, bottom: s.y + r }; };
    const left = p.left && plan ? planPaths(v, p.left, taken).flatMap(({ d }) => at(d)) : [], long = aircraft ? aircraft.right - aircraft.left : 0, body = aircraft ? [{ ...aircraft, right: aircraft.left + long * 0.3 }, { ...aircraft, top: aircraft.top + long * 0.14 }] : [], branch = first < Infinity ? at(track(v, first, Math.max(...p.stretches.map((s) => s.to)))) : [], tell = (what: string) => wrong.push(`${name} at ${width}: ${what}`);
    // Its fin, and all of it with the nose up.
    if (body.some((b) => hits(left, b))) tell('the plan touches the aircraft');
    for (const s of stops) {
      if (s.look !== 'dot') { if (hits(left, words(s))) tell(`the plan touches the name of ${s.stop.id}`); if (hits(branch, words(s))) tell(`the branch touches the name of ${s.stop.id}`); }
      if (s.faint ? hits(branch, mark(s)) : s.stop.at > (p.left?.fades ? p.left.from : first) + 0.01 && hits(left, mark(s))) tell(`a line touches ${s.stop.id}`);
      // Not only cut out there: the plan goes on over the stop.
      if (p.left && plan && !p.left.fades && !s.faint && s.stop.at > p.left.from + 1.5 && s.stop.at <= p.left.to && v.y(s.stop.at) - v.over(s.stop.at) < 20) tell(`the plan runs at ${s.stop.id}`);
    }
    const ld = p.left?.nodes.find((n) => n.id === 'left-ld'), x = ld ? v.x(ld.at) : -1;
    if (plan && x > 0 && x < width && !stops.some((s) => s.stop.id === 'left-ld')) tell('the plan has no landing');
    if (/^debrief, (back|elsewhere)/.test(name) && !plan) tell('the plan is gone');
    // The debrief has the time of the landing and of each time the flight left its line.
    for (const n of told.camera.part === 'whole' ? p.nodes : []) if (/^(ld|turn|around|rejected)/.test(n.id) && !stops.some((s) => s.stop.id === n.id && s.look !== 'dot')) tell(`${n.id} has no time`);
    // A line that ends has its landing, with its name.
    if (p.left?.fades && plan !== stops.some((s) => s.faint)) tell('the plan goes to nothing');
    if (p.left?.fades && width < 600 && !stops.some((s) => s.stop.id === 'left-ld' && (s.look === 'full' || meet(aircraft!, { left: s.x - 16, right: s.x + 16, top: s.y - 16, bottom: s.y + 16 })))) tell('the landing that was not made is gone');
    // Between the fork and where it is first seen all of it is under something.
    const starts = p.left ? v.x(p.left.from) : 0, place = (px: number) => (px - v.x(0)) / (v.x(1) - v.x(0)), bared = left.length && starts > 0 ? Array.from({ length: 200 }, (_, i) => starts + i * 3).filter((px) => px < Math.min(...left.map((o) => o.x)) - 6 && !hits([{ x: px, y: v.over(place(px)) }], { left: starts - 16, right: starts + 16, top: 0, bottom: height }) && ![...body, ...all.taken.filter((b) => b !== aircraft)].some((b) => hits([{ x: px, y: v.over(place(px)) }], { left: b.left - 6, right: b.right + 6, top: b.top - 6, bottom: b.bottom + 6 }))) : [];
    if (bared.length > 1) tell(`the plan begins away from the fork, ${bared.map(Math.round)}`);
  }
  assert.deepEqual(wrong, []);
});

test('on the way to another leg the plan is cut where the stops are then', () => {
  const p = drawn(goes('elsewhere', 'vatsim-cruise', 12)), size = { width: 1304, height: 398, edge: 40 }, from = viewOf({ ...p, camera: { ...p.camera, to: p.camera.to + 4 } }, { ...drawnOf(p), to: p.camera.to + 4 }, size), there = viewOf(p, drawnOf(p), size), l = layoutOf(p, drawnOf(p), there), v = viewBetween(from.frame, there, 0.3), cuts = cutsOf(l, there, v, null), full = carried(l, there, v).stops.filter((s) => s.look === 'full');
  assert.ok(full.length > 2 && full.some((s) => Math.abs(s.x - l.stops.find((o) => o.stop === s.stop)!.x) > 20));
  for (const s of full) assert.ok(cuts.some((b) => Math.abs((b.left + b.right) / 2 - s.x) < 1 && Math.abs((b.top + b.bottom) / 2 - s.y) < 2), s.stop.id);
});

test('the branch leaves the line at its height, and what stays of the plan begins there too', () => {
  for (const s of [goes('back'), goes('elsewhere', 'vatsim-cruise'), goes('back', 'vatsim-descent'), round(1), round(2), gone('XEXA')]) {
    const p = drawn(s), v = viewOf(p, drawnOf(p), { width: 1304, height: 398 });
    for (const { at } of p.branches!) assert.ok(Math.abs(v.y(at + 1e-4) - v.y(at)) < 0.5 && Math.abs(v.y(at + 0.02) - 2 * v.y(at) + v.y(at - 0.02)) < 0.25, 'without a bend');
    if (p.left) assert.ok(Math.abs(v.over(p.left.from) - v.y(p.left.from)) < 0.5);
    assert.ok(Math.abs(v.y(p.nodes.find((n) => n.id === 'ld')!.at) - v.ground) < 0.5, 'the landing is on the ground');
    layouts(p);
  }
});

test('on a longer line the words of the last stop stand clear of those of the landing with its small steps', () => {
  const { told, debrief } = debriefViews.rejected(), p = pictureOf(pathOf(storedFlight(told, debrief), debrief, false), { from: 'XEXA', to: 'XEXB' }, null).model, now = drawnOf(p);
  const { stops } = layoutOf(p, now, viewOf(p, now, { width: 712, height: 864, edge: 40 }), { under: 'ld', width: 130, height: 50 }), [ld, on] = ['ld', 'on'].map((id) => stops.find((x) => x.stop.id === id)!);
  assert.ok(ld.look === 'full' && Math.abs(ld.timeY - on.timeY) > 17, `${ld.timeY} and ${on.timeY}`);
});

test('the debrief of a flight that arrived is one line, whatever airport its places were read at', () => {
  const { told, debrief } = debriefViews.done(), path = (d = debrief) => pictureOf(pathOf(storedFlight(told, d), d, false), { from: 'XEXA', to: 'XEXB' }, null).model;
  debrief.keptPlaces = [{ stage: 'taxiIn', at: debrief.figures.landedAt, name: 'Runway 16', airport: 'XEXZ', rollBegan: null }];
  assert.ok(!ids(path()).includes('turn') && !path().left);
  const turn = path({ ...debrief, ended: { kind: 'returned', airport: 'XEXA' } }).nodes.find((n) => n.id === 'turn')!;
  assert.deepEqual([turn.label, turn.time], ['Turned back', null]);
});

test('where a branch leaves the line is fixed with the yes: no top that is told or taken back later moves it', () => {
  for (const [name, stage] of [['vatsim-cruise', 'cruise'], ['vatsim-descent', 'descent'], ['vatsim-climb', 'climb']] as const) {
    const turn = (change: (f: NonNullable<Snapshot['flight']>) => void) => { const s = goes('back', name); change(s.flight!); return drawn(s).nodes.find((n) => n.id === 'turn')!.at; }, at = turn(() => {});
    const early = goes('back', name).flight!.figures.takeOffAt!;
    assert.equal(goes('back', name).flight!.goingTo!.stage, stage);
    assert.equal(turn((f) => { f.stages = f.stages.filter((e) => e.id !== 'cruise' && e.id !== 'descent'); }), at, name);
    assert.equal(turn((f) => { f.stages = [...f.stages, { id: 'cruise', at: early, repeat: true }, { id: 'descent', at: early, repeat: true }]; }), at, name);
  }
});

test('interrupted after two rejections the flight stands where its line was, with no stop ahead on it', () => {
  const s = load('interrupted-restart');
  Object.assign(live.interruption(s)!, { stageBefore: 'taxiOut' });
  rejected(s, 9, 4);
  s.flight!.figures.offBlocksAt = later(s, -30);
  const { model: p } = interruptedOf(s, { lost: false, last: null })!.picture;
  assert.deepEqual(ids(p).slice(-2), ['rejected1', 'rejected2']);
  assert.ok(p.aircraft.at > p.nodes.at(-1)!.at && !p.aircraft.placed);
});

test('landed elsewhere without a word and interrupted in the taxi in, the branch stays and the aircraft is where it was', () => {
  const s = gone('XEXC'), m = model(s), last = remember(s, m, null), end = live.planFixes(s)!.at(-1)!, i = live.interruption(load('interrupted-restart'))!;
  const at = (latitude: number, page: LastPlace | null) => { const cut = structuredClone(s); Object.assign(cut.stage, { id: null }); Object.assign(cut.flight!, { status: 'interrupted', place: null, airportPlace: null, interruption: { ...i, stageBefore: 'taxiIn', landedAt: s.flight!.figures.landedAt, lastSeen: { ...i.lastSeen, latitude, longitude: end.lon } } }); return interruptedOf(cut, { lost: false, last: page })!.picture.model; };
  for (const page of [last, null]) assert.ok(ids(at(end.lat! + 2, page)).includes('turn') && Math.abs(at(end.lat! + 2, page).aircraft.at - m.picture.model.aircraft.at) < 1e-9);
  assert.ok(!ids(at(end.lat!, null)).includes('turn'));
});

test('leaving stands that were not read the line still goes on to the right, and a flight that then flew has its rejections in the debrief', () => {
  const s = taxi('taxiOut', 40, 20), f = s.flight!, before = taxi('taxiOut', 40, 20);
  f.keptPlaces = before.flight!.keptPlaces = [];
  before.flight!.figures.offBlocksAt = later(s, -30);
  const stand = structuredClone(before);
  Object.assign(stand.stage, { id: 'prepare' });
  f.figures.offBlocksAt = later(s, -5);
  assert.ok(drawn(s).nodes[0].at >= drawn(stand).aircraft.at && drawn(s).aircraft.at > drawn(before).aircraft.at);
  const { told, debrief } = debriefViews['rejected, parked']();
  const p = pictureOf(pathOf(storedFlight(told, debrief), debrief, false), { from: 'XEXA', to: 'XEXB' }, null);
  assert.deepEqual(p.model.nodes.slice(0, 5).map((n) => [n.id, n.label, n.time]), [['standBefore', 'Parking 25', null], ['rejected1', 'Rejected', '09:43Z'], ['gateOut', 'Parking 12', null], ['off', 'Off blocks', '10:03Z'], ['taxiOut', 'Taxi out', null]]);
  assert.match(p.label, /after a rejected take-off$/);
  layouts(p.model);
  // Rejected again after that stand, and back at one: each stop has its own name.
  const never = debriefViews.returned();
  never.debrief.rejected!.unshift({ ...never.debrief.rejected![0], at: new Date(Date.parse(never.debrief.figures.offBlocksAt!) - 20 * 60000).toISOString() });
  const all = ids(pictureOf(pathOf(storedFlight(never.told, never.debrief), never.debrief, false), { from: 'XEXA', to: 'XEXB' }, null).model);
  assert.ok(new Set(all).size === all.length && all[0] === 'standBefore' && all.at(-1) === 'stand', `${all}`);
});

/** The same evening for the same number. */
function random(seed: number): () => number { let a = seed; return () => { a = (a * 1103515245 + 12345) % 2147483648; return a / 2147483648; }; }
test('some hundred random evenings: the aircraft never goes left, and the line is the same after a restart', () => {
  for (let seed = 1; seed <= 200; seed++) {
    const r = random(seed * 7919), rejections: string[] = [], arounds: string[] = [], t0 = Date.parse('2026-01-10T10:00:00Z'), iso = (m: number) => new Date(t0 + m * 60000).toISOString();
    let clock = 0, off = 0, last: LastPlace | null = null, at = -Infinity, took: string | null = null, going: GoingTo | undefined, stages: { id: string; at: string; repeat: boolean }[] = [], why = '';
    const see = (s: Snapshot, stage: string, place?: object) => {
      const f = s.flight!;
      s.now = s.sim.lastSampleAt = iso(clock);
      Object.assign(f, { id: `${seed}`, stages: stages.filter(() => r() > 0.2), rejections: [...rejections], goArounds: arounds.length ? [...arounds] : undefined, goingTo: going, keptPlaces: r() < 0.5 ? [] : f.keptPlaces?.filter((p) => p.stage === 'none') });
      Object.assign(f.figures, { offBlocksAt: iso(off), takeOffAt: took });
      if (f.ground) Object.assign(f.ground, { since: iso(clock), way: undefined });
      if (place && f.place) Object.assign(f.place, place);
      // A reopened page knows nothing of before.
      const m = model(s, last), p = m.picture.model, fresh = model(s).picture.model, line = (x: typeof p) => JSON.stringify([x.nodes.map((n) => [n.id, n.at, n.time]), x.left, x.branches]);
      why += ` ${stage}:${p.aircraft.at.toFixed(2)}`;
      assert.ok(p.aircraft.at >= at - 1e-9, `${seed}:${why}`);
      if (stage !== 'stand') assert.equal(line(fresh), line(p), `${seed}:${why}`);
      assert.ok(fresh.aircraft.at <= p.aircraft.at + 1e-9, `${seed}:${why} and ${fresh.aircraft.at}`);
      [last, at] = [remember(s, m, last), p.aircraft.at];
    };
    const ground = (part: string) => { clock += 1 + r() * 4; see(taxi(part), part); };
    off = clock;
    ground('taxiOut');
    while (r() < 0.45) {
      ground('takeOffRoll');
      rejections.push(iso(clock += 0.5));
      ground('taxiOut');
      if (r() < 0.5) { clock += 10; see(returned(stageViews.stages.loaded()[0]), 'stand'); off = clock += 10; ground('pushback'); ground('taxiOut'); }
    }
    ground('takeOffRoll');
    took = iso(clock += 1);
    // The plan of the fixtures begins at another time: only how long it takes counts.
    const legs = [['climb', 'vatsim-climb', 12], ['cruise', 'vatsim-cruise', 9], ['descent', 'vatsim-descent', 11], ['approach', 'vatsim-approach', 3]] as const;
    let end = 0;
    for (const [stage, name, minutes] of legs) {
      if (going && end <= clock) break;
      stages = [...stages, { id: stage, at: iso(clock), repeat: false }];
      const until = clock + minutes * (0.6 + r());
      while (clock < until && !(going && clock >= end)) {
        clock += 1 + r() * 2;
        if (!going && r() < 0.12) {
          // Without a fork the tops alone move the place: here only the step onto the branch counts.
          const s = load(name), rest = Math.max(0, until - clock), left = { tocMinutes: rest, todMinutes: rest, toGoMinutes: rest };
          if (!arounds.length) at = -Infinity;
          see(s, stage, stage === 'climb' ? left : { ...left, tocMinutes: null, ...(stage !== 'cruise' && { todMinutes: null }) });
          going = { kind: 'back', airport: 'XEXA', name: null, booked: 'XEXB', seenAt: null, saidAt: iso(clock), stage }; end = clock + 4 + r() * 12; }
        const left = Math.max(0, going ? end - clock : until - clock);
        if (going) see(goes('back', name), `back in ${stage}`, { toGoMinutes: left });
        else if (stage === 'approach' && r() < 0.3) { arounds.push(iso(clock)); see(round(1), 'around', { toGoMinutes: 8 }); }
      }
    }
    // Taken back, the flight is on the booked line again.
    if (going && r() < 0.3) [going, last, at] = [undefined, null, -Infinity];
    clock += 1;
    const down = stageViews.stages.taxiIn()[0];
    down.flight!.figures.landedAt = iso(clock);
    if (going || !arounds.length) see(down, 'taxiIn');
  }
});
