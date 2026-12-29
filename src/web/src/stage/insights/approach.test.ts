// The words of Approach in depth: what is said of the speed, of too little, and of what was not recorded.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { lanes } from '../../approaches.ts';
import type { ApproachesView, ApproachPoint, CheckId, FlownApproach } from '../../state.ts';
import { anApproach, someApproaches } from '../../testing/approaches.ts';
import { approachViews, bandOf } from '../../testing/approachViews.ts';
import { close, source } from '../../testing/dom.ts';
import { last20Views } from '../../testing/last20Views.ts';

after(close);
const { gatesOf, headOf, howApproach, howGates, inDepth, noneSay, outOf, speedSettledAt, words } = await source('/src/stage/insights/approach.ts') as typeof import('./approach.ts');
const { goesWith } = await source('/src/stage/insights/goesWith.ts') as typeof import('./goesWith.ts');
const TODAY = '2026-01-10';
/** Within 10 kt from here on, and well over it before. */
const slowed = (nm: number, over: Partial<FlownApproach> = {}, n = 0): FlownApproach => { const a = anApproach(n); return { ...a, points: a.points.map((p) => ({ ...p, speedKt: p.distanceNm > nm ? 160 : 140 })), ...over }; };
const depth = (approaches: FlownApproach[]) => inDepth({ approaches, leftOut: 0 }, TODAY)!;
const speed = (approaches: FlownApproach[]) => depth(approaches).reads.find((r) => r.name === 'Speed.')?.text;
const change = (a: FlownApproach, from: number, to: number, more: Partial<ApproachPoint>) => ({ ...a, points: a.points.map((p) => (p.distanceNm <= from && p.distanceNm >= to ? { ...p, ...more } : p)) });

test('risk 1: the speed is settled from where it stays within 10 kt of the own touchdown speed, and not told without that speed', () => {
  assert.equal(speedSettledAt(slowed(4.25)), 4.25);
  assert.equal(speedSettledAt(slowed(4.25, { touchdownSpeedKt: null })), null);
  // Held against its own: the same speeds with another touchdown speed are not settled.
  assert.equal(speedSettledAt(slowed(4.25, { touchdownSpeedKt: 120 })), 0);
  // Exactly 10 kt counts, a knot more does not; too slow is not settled either.
  assert.deepEqual([146, 147, 126, 125].map((speedKt) => speedSettledAt(change(slowed(4.25), 2, 2, { speedKt }))), [4.25, 1.75, 4.25, 1.75]);
});

test('risk 2: a change inside a gap, and no speed near the runway, are not told', () => {
  assert.equal(speedSettledAt(change(slowed(4.25), 4.5, 4.5, { speedKt: null })), null);
  assert.equal(speedSettledAt(change(slowed(4.25), 1, 0.25, { speedKt: null })), null);
  assert.equal(speedSettledAt(change(slowed(4.25), 3, 3, { speedKt: null })), null);
  assert.equal(speedSettledAt(slowed(4.25, { points: [] })), null);
});

test('risk 2: "usually" needs ten approaches before with a speed; the last flight stands alone under it', () => {
  const before = (n: number) => Array.from({ length: n }, (_, i) => slowed(3 + i / 2, {}, i + 1));
  assert.equal(speed([slowed(1.75), ...before(10)]), 'Usually settled by 5 NM. Last night by 1.8 NM.');
  assert.equal(speed([slowed(1.75), ...before(9)]), 'Last night settled by 1.8 NM.');
  assert.equal(speed([slowed(1.75), ...before(9), slowed(5, { touchdownSpeedKt: null })]), 'Last night settled by 1.8 NM.');
  assert.equal(speed([slowed(1.75, { touchdownSpeedKt: null }), ...before(10)]), 'Usually settled by 5 NM.');
  // One that was never settled counts as settled at the runway, so the usual place is not told better than it is, and it is one that was flown.
  assert.equal(speed([slowed(-1), ...before(6), ...Array.from({ length: 4 }, () => slowed(-1))]), 'Usually settled by 3 NM. Last night not before the runway.');
  assert.equal(speed([slowed(-1), ...before(2)]), 'Last night not settled before the runway.');
});

test('risk 2: path, gear and flaps are said as today, "usually" from ten approaches before', () => {
  for (const count of [1, 4, 10, 11]) {
    const { approaches } = someApproaches(count), { reads } = depth(approaches), today = lanes(approaches, TODAY).reads;
    assert.deepEqual(reads.filter((r) => r.name !== 'Speed.').map((r) => `${r.name} ${r.text}`), today.map((r) => `${r.strong} ${r.text[0].toUpperCase()}${r.text.slice(1)}`));
    assert.equal(reads.some((r) => /^(Gear|Landing)/.test(r.name) && r.text.includes('usually')), count > 10, `${count}`);
    assert.equal(reads.some((r) => r.name === 'Speed.' && r.text.startsWith('Usually')), count > 10, `${count}`);
  }
  const nothing = change(slowed(4, { touchdownSpeedKt: null }), 10, 0, { heightFt: null, speedKt: null, flaps: null, gearDown: null });
  assert.deepEqual(depth([nothing]).reads, []);
});

test('no advice on the flaps, whatever was flown', () => {
  for (const count of [1, 4, 10]) assert.doesNotMatch(JSON.stringify(depth(someApproaches(count).approaches)), /earlier|later|one mile|too (late|early)|should|try/i);
});

test('E5: 21 are read, so the usual leaves out two at each end; it gets narrow only where a band is drawn', () => {
  const many = someApproaches(21).approaches;
  assert.equal(depth(many).signs.band?.key, 'your usual, 20 approaches');
  assert.match(headOf({ approaches: many, leftOut: 0 }).sub!, /your usual gets narrow/);
  // Of a longer range the band is of all of it, and what is usual stays that of the 20 before the last one.
  const longer = someApproaches(178).approaches, wide = (range: 'all' | '50', of = longer, flights = of.length): ApproachesView => ({ approaches: many, leftOut: 0, band: bandOf(of, range, flights) }), without = longer.map((a, i) => (i % 9 ? a : { ...a, touchdownSpeedKt: null }));
  assert.deepEqual([wide('all'), wide('50', longer.slice(0, 50)), wide('all', longer.slice(0, 170), 178), wide('50', without.slice(0, 40), 50)].map((v) => { const d = inDepth(v, TODAY)!; return [d.signs.band, d.over]; }),
    ['all 178', 'your last 50', '170 of 178', '35 to 40 of your last 50'].map((n) => [{ key: `${n} approaches`, far: 'the edge of the band' }, 'Your usual is from the 20 approaches before the last one.']));
  assert.deepEqual(inDepth(wide('all'), TODAY)!.reads, depth(many).reads);
  assert.equal(headOf(wide('all')).sub, 'All 178 approaches. Where the band gets narrow early, you are settled early.');
  assert.match(headOf({ ...wide('all'), band: bandOf(longer.slice(0, 60), 'all', 178, 118) }).line, / · 118 approaches still being worked out$/);
  // Too few for a band: what was read is drawn as it is.
  assert.equal(inDepth({ ...wide('all', longer.slice(0, 9), 60), approaches: longer.slice(0, 9) }, TODAY)!.signs.band, undefined);
  const bare = many.map((a) => change(a, 10, 0, { heightFt: null, speedKt: null }));
  assert.match(headOf({ approaches: bare, leftOut: 0 }).sub!, /the lines meet/);
  assert.equal(depth(bare).signs.band, undefined);
});

test('the head line: the type when it is one, and the flights that are left out', () => {
  const view = someApproaches(3, 2);
  assert.deepEqual(headOf(view), { sub: 'Your last 3 approaches. Where the lines meet early, you are settled early.', line: 'XTRI · from 10 NM to the runway · 2 flights left out: no approach was recorded' });
  view.approaches[1].aircraft = 'XTWN';
  assert.equal(headOf({ ...view, leftOut: 0 }).line, 'from 10 NM to the runway');
  assert.equal(headOf(someApproaches(1, 1)).sub, 'One approach so far. The next ones are drawn over it.');
  for (const none of [null, { approaches: [], leftOut: 2 } as ApproachesView]) assert.deepEqual(headOf(none), { sub: null, line: 'from 10 NM to the runway' });
  assert.deepEqual([noneSay(0), noneSay(1), noneSay(2)], ['', ' 1 flight without a recorded approach.', ' 2 flights without a recorded approach.'].map((more) => `Your approaches show here after your first landing.${more}`));
  assert.equal(inDepth({ approaches: [], leftOut: 0 }, TODAY), null);
});

test('the words at the 1,000 ft gate stand where the approach was at it, and none beyond the lane', () => {
  const at = (off: number) => { const a = anApproach(0); return { ...a, points: a.points.map((p) => ({ ...p, heightFt: Math.round(p.distanceNm * 318.44 + off) })) }; };
  assert.deepEqual(depth([at(60)]).height.say, { nm: 3, text: 'about 60 ft above' });
  assert.equal(depth([at(-60)]).height.say?.text, 'about 60 ft below');
  assert.equal(depth([at(400)]).height.say, null);
});

test('what is not drawn says why, with the flight it is about', () => {
  const { config, speed: s } = depth([slowed(4, { touchdownSpeedKt: null, flapsReason: 'neverMoved', gearReason: 'gap' })]);
  assert.equal(s.why, 'Not drawn for last night: the touchdown speed was not recorded.');
  assert.deepEqual(config.why, ["Not drawn for last night. Flaps: The value never changed all flight, so wayPoint can't trust it. Gear: The recording has a gap."]);
  assert.equal(depth([slowed(4)]).speed.why, 'Not drawn for last night: no speed was recorded.');
});

test('the gates: the heading has the flights that are shown, and what was not recorded is no "not yet"', () => {
  const { insights, page } = approachViews.usual(), full = gatesOf(page, insights)!, judged = full.rows[0].values.filter((v) => v !== 'none'), left = 20 - judged.length;
  assert.equal(full.title, 'Gates, last 20');
  assert.ok(full.say.startsWith(`${judged.filter((v) => v === 'yes').length} of ${judged.length} stable by 1,000 ft. ${left} not recorded.`));
  assert.match(full.label, new RegExp(`^Gates: stable at 1,000 ft on ${judged.filter((v) => v === 'yes').length} of ${judged.length}, stable at 500 ft on \\d+ of \\d+$`));
  const all = approachViews.all(), every = gatesOf(all.page, all.insights, true)!, stable = all.page.flights.filter((f) => f.gates[0].stable).length;
  assert.deepEqual([every.title, every.flights.length], ['Gates, the newest 50 of 179', 50]);
  assert.ok(every.say.startsWith(`${stable} of 179 stable by 1,000 ft.`));
  assert.equal(gatesOf({ flights: all.page.flights.slice(-38) }, all.insights, true)!.title, 'Gates, all 38');
  const one = approachViews.nothing(), [none] = one.page.flights.slice(-1), alone = gatesOf({ flights: [none] }, one.insights)!;
  assert.deepEqual([alone.title, alone.label, alone.flights[0].said], ['Gates', 'Gates: 1,000 ft not recorded, 500 ft not recorded', '1,000 ft not recorded; 500 ft not recorded']);
  assert.match(alone.say, /^1 not recorded\./);
  assert.equal(gatesOf({ flights: [] }, insights), null);
});

test('what was out: every part that is out, inside or not recorded is said once, a figure only of that flight, and never a cause', () => {
  const { insights, page } = approachViews.usual(), last = page.flights.at(-1)!, check = (id: CheckId, ok: boolean | null) => ({ id, ok, reason: null }), some = (checks: ReturnType<typeof check>[], view = insights) => outOf({ flights: [{ ...last, gates: [{ feet: 1000, stable: false, reason: null, checks }] }] }, view)[0];
  assert.equal(some([check('speed', true), check('sink', false), check('flaps', false), check('path', null)]), 'At 1,000 ft the sink rate was too high, 742 ft/min, the flaps were not set yet. The rest was inside: speed. Glide path and localiser not recorded.');
  assert.equal(some([check('speed', true), check('path', null)]), 'At 1,000 ft all that was recorded was inside. Glide path and localiser not recorded.');
  assert.equal(some([check('speed', null)]), 'At 1,000 ft nothing was recorded.');
  assert.equal(some([]), 'At 1,000 ft nothing was recorded.');
  // The debrief at hand is another flight's: its figures stay out. A change that is the most when it is written is no "changed by 5 where 5 is the most".
  const other = structuredClone(insights), near = structuredClone(insights);
  other.home.latest!.id = 'another';
  near.home.latest!.metrics['gate1000.speedChange'].value = -5.3;
  for (const view of [other, near]) assert.match(some([check('speed', false)], view), /^At 1,000 ft the speed was not steady\.$/);
  for (const make of Object.values(approachViews)) { const { insights: view, page: its } = make(); assert.doesNotMatch(JSON.stringify([outOf(its, view), gatesOf(its, view), goesWith(its.descent)]), /because|due to|leads to|caus|undefined|NaN/i); }
});

test('what goes with it: two counts only from eight flights in each group, else how many are still missing', () => {
  const pair = approachViews.usual().page.descent, of = (first: number, second: number, more = {}) => goesWith({ ...pair, enough: false, first: { ...pair.first, count: first, met: null }, second: { ...pair.second, count: second, met: null }, ...more });
  assert.deepEqual(goesWith(pair), { groups: [{ id: 'late', name: 'Started down more than 2 min late', count: 31, of: 63 }, { id: 'notLate', name: 'All others', count: 99, of: 116 }] });
  assert.deepEqual([of(7, 40), of(9, 3), of(20, 20, { waits: true })], [{ waits: 'After 8 flights that started down more than 2 min late. 7 so far.' }, { waits: 'After 8 flights that did not start down late. 3 so far.' }, { waits: 'Your older flights are still being worked out.' }]);
});

test('how it is measured: from where, against what, and what is left out', () => {
  const view = last20Views.full(), { method } = howApproach(view).measure;
  assert.match(method, /^Distance and height are measured from your touchdown point\. The path is a geometric 3° path, not the runway's own glide path\. Settled is within 60 ft of it\. Flaps are the handle's position number\. Speed is above that flight's own touchdown speed\. It is settled within 10 kt of it\. Your usual needs 10 approaches before the last one\. At each distance the band drops the one or two highest and lowest values\. Method /);
  assert.match(howGates(view).measure.method, /^The gates are 1,000 ft and 500 ft above your touchdown point\. Stable means speed trend, sink rate, configuration and path are inside their limits\. A small point means not recorded\./);
  assert.equal(words.few, 'Too little was recorded to say.');
});
