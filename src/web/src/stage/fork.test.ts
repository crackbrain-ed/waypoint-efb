// Where a flight leaves its line: what is drawn begins with a fact, the aircraft always goes on to the right, and the same flight looks the same live, after a restart and in the debrief.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Snapshot } from '../state.ts';
import { storedFlight } from '../storedFlight.ts';
import { debriefViews } from '../testing/debriefViews.ts';
import { goes } from '../testing/goingViews.ts';
import { silence } from '../testing/missingViews.ts';
import { around, rejected, returned, stageViews } from '../testing/stageViews.ts';
import { drawnOf, forWidth, layoutOf, viewOf, type LinePicture } from '../ui/line/geometry.ts';
import { drawnAt, type Fork, type Leaves } from './fork.ts';
import { pathOf } from './debrief/path.ts';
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
const gone = (airport: string): Snapshot => { const s = stageViews.stages.taxiIn()[0]; s.flight!.keptPlaces = [{ stage: 'taxiIn', at: s.flight!.figures.landedAt, name: 'Runway 16', airport, rollBegan: null }]; return s; };
const ids = (p: Pick<LinePicture, 'nodes'>) => p.nodes.map((n) => n.id);
/** What a page of this width draws: no two boxes meet, and each stop stands once. */
function layouts(told: ReturnType<typeof drawn>) {
  return SIZES.map(([width, height]) => {
    const p = forWidth(told, width), now = drawnOf(p), all = layoutOf(p, now, viewOf(p, now, { width, height, edge: width < 600 ? 18 : 40 }));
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

test('landed at another airport without a word: the branch is there with the landing, back with its highest point and elsewhere without a time, and an airport that was not read draws none', () => {
  const back = drawn(gone('XEXA')), other = drawn(gone('XEXC')), unread = gone('XEXC');
  assert.match(back.nodes.find((n) => n.id === 'turn')!.time!, /Z$/);
  assert.deepEqual([other.nodes.find((n) => n.id === 'turn')!.label, other.nodes.find((n) => n.id === 'turn')!.time], ['Diverted', null]);
  Object.assign(unread.flight!.keptPlaces![0], { airport: null });
  delete unread.flight!.airportPlace;
  for (const s of [unread, gone('XEXB')]) assert.ok(!ids(drawn(s)).includes('turn') && !drawn(s).left);
  assert.ok(back.aircraft.at >= drawn(stageViews.stages.taxiIn()[0]).aircraft.at, 'the landing is not a step back');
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
  const s = goes('back', 'vatsim-cruise'), told = drawn(s), land = told.nodes.find((n) => n.id === 'ld')!.at, from = (was: number) => drawn(s, { flight: s.flight!.id, at: 8, drawn: was }).aircraft.at;
  assert.equal(from(told.aircraft.at + 0.3), told.aircraft.at + 0.3);
  assert.ok(from(land + 5) < land && from(land + 5) > told.aircraft.at);
});

test('without its place the aircraft on a branch is held where it was, and is not said to be there', () => {
  const s = goes('back'), m = model(s), last = remember(s, m, null);
  Object.assign(s.flight!.place!, { toGoNm: null, toGoMinutes: null, landingAbout: null });
  const held = drawn(s, last);
  assert.deepEqual([held.aircraft.at, held.aircraft.placed, held.aircraft.dim], [m.picture.model.aircraft.at, false, true]);
});

test('a flight that went elsewhere looks in the debrief as it did live, and its planned line stays; after a go-around it does not', () => {
  for (const [view, id, stays] of [['back', 'turn', true], ['elsewhere', 'turn', true], ['around', 'around1', false]] as const) {
    const { told, debrief } = debriefViews[view](), [own, stored] = [debriefViews[view]().own ? told : storedFlight(told, debrief), storedFlight(told, debrief)].map((s) => pictureOf(pathOf(s, debrief, false), { from: 'XEXA', to: 'XEXB' }, null));
    assert.deepEqual(own.model.nodes, stored.model.nodes);
    assert.deepEqual([ids(own.model).includes(id), !!own.model.left, own.model.nodes.some((n) => n.id === 'tod' && stays)], [true, stays, false]);
    assert.equal(own.model.aircraft.at, own.model.nodes.at(-1)!.at);
    if (!stays) continue;
    assert.ok(own.model.left!.nodes.at(-1)!.at > own.model.nodes.at(-1)!.at, 'no two landings on one line');
    const live = stageViews.stages.taxiIn()[0], { figures } = debrief;
    Object.assign(live.flight!, { goingTo: debrief.goingTo, figures, plan: { ...live.flight!.plan, times: debrief.plan!.times }, stages: [{ id: 'cruise', at: debrief.topOfClimbAt, repeat: false }] });
    assert.ok(Math.abs(drawn(live).nodes.find((n) => n.id === 'turn')!.at - own.model.nodes.find((n) => n.id === 'turn')!.at) < 1e-6);
    layouts(own.model);
  }
});

test('the branch leaves the line at its height, and what stays of the plan begins there too', () => {
  for (const s of [goes('back'), goes('elsewhere', 'vatsim-cruise'), goes('back', 'vatsim-descent'), round(1), round(2), gone('XEXA')]) {
    const p = drawn(s), v = viewOf(p, drawnOf(p), { width: 1304, height: 398 });
    for (const { at } of p.branches!) assert.ok(Math.abs(v.y(at + 1e-4) - v.y(at)) < 0.5);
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
