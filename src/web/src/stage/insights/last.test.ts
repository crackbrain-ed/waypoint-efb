// The last flight in words: what leads, the line under it and the mark on the way are of one value; the words of all seven values; and what is
// said where something is missing.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { Debrief, Insights, Measure, MeasureId } from '../../state.ts';
import { fast, first, homeViews, landed, latest, newType, noPlan, nothing, odd, onlyGround, ORDER, three, unread, usualOf, waiting, withoutG } from '../../testing/homeViews.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { loadInsights } from '../../testing/snapshots.ts';
import { learn } from '../../tools.ts';
import { pageOf } from './answers.ts';
import { howHome, importedSay, lastFlight, lastWords } from './last.ts';
import { countSay, measures, stripOf } from './measures.ts';

learn(wholeCatalogue());
const said = (view: Insights) => { const { lead, say } = lastFlight(view)!; return [lead.figure ?? lead.sign, lead.unit, say]; };
const slip = (view: Insights) => lastFlight(view)!.slip!;
const near = (now: number, then: number) => assert.ok(Math.abs(now - then) < 0.05, `${now} is not ${then}`);

test('risk 4: the figure, the line under it and the mark on the way are of one value', () => {
  const cases: [Insights, unknown[], MeasureId | null][] = [
    [latest(), ['6', 'min late into the descent', '16 of your last 20 started down between 4 min early and 5 min late.'], 'descent'],
    [onlyGround(), ['64', 'min from Dispatch to off blocks', '16 of your last 20 took 31 to 51 min.'], 'pushback'],
    [fast(), ['27', 'kt above your touchdown speed at 1,000 ft', '16 of your last 20 were between 5 and 21 kt over the touchdown speed there.'], 'speed'],
    [landed('hard', 1.92, 640), ['1.92', 'G, a hard landing', '16 of your last 20 were between 1.19 and 1.42 G.'], 'touchdown'],
    [nothing(), ['1.24', 'G, a good landing', 'All 7 values inside your usual.'], null],
    [first(), ['14', 'min after the plan on stand', 'Off blocks was 15 min late.'], null],
  ];
  for (const [view, words, stoodOut] of cases) {
    assert.deepEqual(said(view), words);
    const last = lastFlight(view)!, row = last.strip!.rows.find((r) => r.id === stoodOut), { mark, moments } = last.slip!;
    if (!row) { assert.equal(mark, undefined); continue; }
    assert.equal(row.outside, true);
    assert.equal(Number(last.lead.figure), Math.abs(row.value!));
    if (mark!.kind === 'part') { assert.equal(mark!.part, 'before'); near(moments[1].flown!, row.value!); continue; }
    assert.ok(mark!.said.startsWith(`${last.lead.figure} ${last.lead.unit}`));
    if (mark!.kind === 'stretch') { near(mark!.flown - mark!.plan, row.value!); assert.equal(mark!.text, row.figure); }
    // The speed is that of 1,000 ft, and every other point that of the landing.
    else assert.equal(mark!.height, stoodOut === 'speed' ? 1000 : 0);
    if (stoodOut === 'touchdown' && mark!.kind === 'point') near(mark!.at, moments[3].flown!);
  }
});

test('risk 2: the words of all seven values say what was, and neither praise nor blame', () => {
  const table: Record<MeasureId, [number, string, string, [number, number], string][]> = {
    descent: [[6, '6 min late', '6 min late into the descent', [-4, 5], 'started down between 4 min early and 5 min late'], [-3, '3 min early', '3 min early into the descent', [0, 5], 'started down between 0 and 5 min late'], [0, 'on the plan', '0 min off the plan at the start of descent', [0, 0], 'started down on the plan']],
    speed: [[22, '+22 kt', '22 kt above your touchdown speed at 1,000 ft', [5, 18], 'were between 5 and 18 kt over the touchdown speed there'], [-4, '\u22124 kt', '4 kt below your touchdown speed at 1,000 ft', [-2, 3], 'were between 2 kt under and 3 kt over the touchdown speed there']],
    touchdown: [[1.4, '1.40 G', '1.40 G, a good landing', [1.1, 1.33], 'were between 1.10 and 1.33 G'], [1.05, '1.05 G', '1.05 G, a good landing', [1.21, 1.21], 'had 1.21 G']],
    point: [[2100, 'about 2,100 ft', '2,100 ft past the threshold (about)', [700, 2000], 'came down about 700 to 2,000 ft past the threshold'], [-100, 'about 100 ft before', '100 ft before the threshold (about)', [900, 900], 'came down about 900 ft past the threshold']],
    centreline: [[40, 'about 40 ft', '40 ft off the centreline (about)', [0, 30], 'were about 0 to 30 ft off it'], [0, 'under 5 ft', '0 ft off the centreline (about)', [0, 0], 'were under 5 ft off it']],
    airTime: [[4, '+4 min', '4 min over the planned air time, wind taken out', [-2, 3], 'were between 2 min under and 3 min over the planned air time'], [0, 'as planned', '0 min off the planned air time, wind taken out', [0, 0], 'were as planned']],
    pushback: [[64, '64 min', '64 min from Dispatch to off blocks', [31, 51], 'took 31 to 51 min'], [12, '12 min', '12 min from Dispatch to off blocks', [38, 38], 'took 38 min']],
  };
  assert.deepEqual(Object.keys(table), ORDER);
  const judged = /\b(well|great|nice|perfect|excellent|better|best|worse|worst|bad|poor|wrong|too|should|must|only|just|sorry|unfortunately|fail\w*|mistake|error|warning|danger\w*|unsafe)\b|!/i;
  for (const id of ORDER) for (const [value, figure, lead, [from, to], usual] of table[id]) {
    const m = measures[id], led = m.lead(value, { exact: false, word: 'good' });
    assert.deepEqual([m.figure(value, false), `${led.figure} ${led.unit}`, m.usual(from, to)], [figure, lead, usual]);
    for (const words of [m.name, figure, lead, usual]) { assert.doesNotMatch(words, judged); assert.doesNotMatch(words, /undefined|NaN/); }
  }
  // Where the sim gave the place nothing is about.
  assert.deepEqual([measures.point.figure(1870, true), measures.centreline.figure(12, true)], ['1,870 ft', '12 ft']);
});

test('under ten flights on the type no usual is told, and how many there are so far', () => {
  assert.deepEqual([first(), three()].map((v) => lastFlight(v)!.strip!.note), ['Your usual shows after 10 flights on this type. 1 so far.', 'Your usual shows after 10 flights on this type. 3 so far.']);
  assert.ok(lastFlight(three())!.strip!.rows.every((r) => r.usual === null && !r.outside));
  assert.equal(lastFlight({ ...latest(), last: { ...latest().last!, usual: usualOf({}, null, 9) } })!.strip!.note, 'Your usual shows after 10 flights on this type. 10 so far, so it is there with the next one.');
  // On a new type what counts all types has its usual already.
  const other = newType(), noteOf = () => lastFlight(other)!.strip!.note;
  assert.equal(noteOf(), 'For the other 5 values your usual shows after 10 flights on this type. 3 so far.');
  assert.deepEqual(lastFlight(other)!.strip!.rows.filter((r) => r.usual).map((r) => [r.id, r.outside]), [['airTime', false], ['pushback', true]]);
  other.logbook[0].aircraft = null;
  assert.equal(noteOf(), "This flight's type is not known, so the other 5 values are not compared.");
  other.last!.usual.measures[5].usual = null;
  assert.equal(noteOf(), "This flight's type is not known, so 5 of the other values are not compared.");
  const strange = first();
  strange.logbook[0].aircraft = null;
  assert.equal(lastFlight(strange)!.strip!.note, "This flight's type is not known, so it is not compared.");
  assert.equal(lastFlight(noPlan())!.strip!.rows[0].figure, 'not known');
});

test('as usual: only a value that is told and has a usual is said to be inside it', () => {
  // So many of the seven can be told, and so many of those have a usual.
  const of = ([told, counted]: number[]) => {
    const view = nothing(), { usual } = view.last!, measures = usual.measures.map((m, i) => (i >= told ? { ...m, value: null, outside: null } : i >= counted ? { ...m, usual: null, outside: null } : m));
    return said({ ...view, last: { ...view.last!, usual: { ...usual, measures, counted } } })[2];
  };
  assert.deepEqual([[7, 7], [5, 5], [1, 1], [0, 0], [7, 5], [3, 1], [3, 0]].map(of), [
    'All 7 values inside your usual.', 'All 5 values wayPoint knows are inside your usual.', 'The one value wayPoint knows is inside your usual.', 'None of its values is known.',
    'All 5 values that can be compared are inside your usual.', 'The one value that can be compared is inside your usual.', 'None of its values can be compared with your usual.']);
});

test('the line under the figure and the rows never contradict: a value under its usual is counted apart', () => {
  const book = (change: (m: Measure, i: number) => Partial<Measure>) => {
    const view = nothing(), { usual } = view.last!, measures = usual.measures.map((m, i) => { const now = { ...m, ...change(m, i) }; return now.value === null || !now.usual ? { ...now, outside: null } : now; });
    return lastFlight({ ...view, last: { ...view.last!, usual: { ...usual, measures, counted: measures.filter((m) => m.outside !== null).length } } })!;
  };
  const close = (m: Measure): Partial<Measure> => (m.id === 'centreline' ? { value: 0, usual: { ...m.usual!, from: 10 } } : {}), lacks = (from: number) => (m: Measure, i: number) => ({ ...close(m), ...(i >= from && { value: null }) });
  assert.deepEqual([7, 5].map((n) => book(lacks(n)).say), ['6 of 7 values are inside your usual, the centreline is closer than usual.', '4 of the 5 values wayPoint knows are inside your usual, the centreline is closer than usual.']);
  assert.equal(book((m) => (m.id === 'centreline' ? close(m) : { value: null })).say, 'Of the values wayPoint knows none is inside your usual: the centreline is closer than usual.');
  assert.match(book(close).strip!.rows[4].said, /^Closer than usual: /);
  // Books by chance, the same ones each time: a value or its usual may be missing, and a value lies anywhere in its usual, the centreline also under it.
  let seed = 7;
  const chance = () => { seed = (seed * 48271) % 2147483647; return seed / 2147483647; };
  for (let n = 0; n < 3000; n++) {
    const { say, strip } = book((m) => { const usual = { ...m.usual!, ...(m.id === 'centreline' && { from: 10 }) }, low = m.id === 'centreline' ? 0 : usual.from; return { value: chance() < 0.3 ? null : low + chance() * (usual.to - low), usual: chance() < 0.3 ? null : usual }; });
    const { rows } = strip!, starts = (words: string) => rows.filter((r) => r.said.startsWith(words)).length, inside = starts('Inside your usual'), closer = starts('Closer than usual'), told = rows.filter((r) => r.value !== null).length;
    const number = /^None|^wayPoint doesn't know any|^Of the values [^:]+ none/.test(say!) ? 0 : say!.startsWith('The one') ? 1 : Number(/\d/.exec(say!)![0]);
    assert.equal(number, inside, say!);
    assert.equal(/closer than usual/.test(say!), closer === 1, say!);
    if (/wayPoint knows (are|is|none)/.test(say!)) assert.equal(told, inside + closer, say!);
    if (/ (of|All) 7 values/.test(` ${say}`)) assert.equal(inside + closer, 7, say!);
  }
});

test('while older flights are worked out it says what is there and how many are to go, and nothing leads', () => {
  const last = lastFlight(waiting())!;
  assert.deepEqual([last.lead.landing, last.say], [true, 'What was different shows when your older flights are worked out: 12 flights to go.']);
  assert.equal(last.strip!.note, 'Your usual is there for 5 of 7 values. The rest comes when your older flights are worked out: 12 flights to go.');
  // On a new type that is not all that is missing.
  const other = newType();
  Object.assign(other, { waiting: 12 }); other.last!.usual.waits = true;
  assert.equal(lastFlight(other)!.strip!.note, 'Your usual is there for 2 of 7 values. The rest comes when your older flights are worked out: 12 flights to go. For 5 values it also takes 10 flights on this type.');
  other.logbook[0].aircraft = null;
  assert.match(lastFlight(other)!.strip!.note!, /12 flights to go\. This flight's type is not known, so 5 values are not compared\.$/);
});

test('with more than one type flown the count says of which flights it is', () => {
  const [descent, pushback] = [0, 6].map((i) => usualOf({ descent: 6, pushback: 64 }, null).measures[i]);
  assert.match(countSay(descent, 2)!, /^16 of your last 20 on this type started down/);
  assert.match(countSay(pushback, 2)!, /^16 of your last 20 took/);
  const rows = stripOf(usualOf({ centreline: 0, descent: 6, touchdown: 1.24 }, 'descent'), latest().logbook[0], { waiting: 0, types: 0 }).rows;
  assert.deepEqual([rows[0], rows[2], rows[1]].map((r) => r.said.split(':')[0]), ['Outside your usual', 'Inside your usual', '16 of your last 20 were between 5 and 21 kt over the touchdown speed there.']);
});

test('without a G the rate leads; without either it says so; without a plan why the minutes are not told', () => {
  assert.deepEqual(said(withoutG()), ['220', 'ft/min, in your band', 'All 6 values wayPoint knows are inside your usual.']);
  const view = withoutG();
  view.logbook[0].rate = null;
  assert.deepEqual(said(view).slice(0, 2), ['Landing not recorded', undefined]);
  assert.deepEqual(said(noPlan()), ['1.24', 'G, a good landing', "wayPoint doesn't know the minutes against the plan. There is no plan."]);
});

test('the evening: every moment at its minute after Dispatch, the parts and their sum, and a part that can\'t be told', () => {
  const { moments, parts, farthest, flown, plan } = slip(latest());
  assert.deepEqual(moments.map((m) => [m.name, m.plan, m.flown, m.time]), [['Dispatch', 0, 0, '06:00Z'], ['Off blocks', 49, 64, '07:04Z'], ['Take-off', 61, 78, '07:18Z'], ['Landing', 166, 179, '08:59Z'], ['On stand', 171, 185, '09:05Z']]);
  assert.deepEqual([flown[0].at, flown.at(-1)!.at, plan[0].at, plan.at(-1)!.at].map(Math.round), [78, 179, 61, 166]);
  assert.equal(farthest, 'before');
  assert.deepEqual(Object.values(parts).map((p) => p && [p.name, p.figure, p.difference]), [['Dispatch to off blocks', '64 min', '+15'], ['Taxi out', '14 min', '+2'], ['Air time', '1:41 h', '\u22124'], ['Taxi in', '6 min', '+1'], ['On stand', '14 min late', undefined]]);
  assert.equal(parts.before.say, 'Off blocks was 15 min late. Services at the stand took 31 of the 64 min. 16 of your last 20 evenings took 31 to 51 min.');
  assert.equal(parts.air.say, 'Air time was 4 min less than planned. Wind \u22125, the rest +1.');
  assert.equal(parts.stand!.say, 'Dispatch to off blocks +15, taxi out +2, air time \u22124, taxi in +1: 14 min late on stand.');
  // The page's line has said the usual minutes already.
  assert.doesNotMatch(slip(onlyGround()).parts.before.say, /of your last/);
  const away = slip(odd());
  assert.deepEqual([away.parts.stand, away.moments[3].plan, away.parts.air.say], [{ name: 'On stand', say: "wayPoint doesn't know how late you were on stand. Where the flight was going is not known." }, null, "wayPoint doesn't know how air time compares with the plan. Where the flight was going is not known."]);
});

test('what was not recorded is said, and nothing is drawn over it', () => {
  const gap = slip(homeViews.gap().insights as Insights);
  assert.deepEqual(gap.notes, ['Not recorded 08:00Z to 08:15Z.']);
  assert.ok(gap.flown.some((p) => p.height === null && p.at === 120));
  const blind = slip(latest((d: Debrief) => { d.profile.points.forEach((p) => { p.heightFt = null; p.altitudeFt = null; }); }));
  assert.deepEqual([blind.flown, blind.mark, blind.notes], [[], undefined, ['The altitude of this flight was not recorded.']]);
  const last = lastFlight(unread())!;
  assert.deepEqual([last.lead.figure, last.slip, last.noSlip], ['1.24', null, "The recording of this flight was not read."]);
  assert.equal(lastFlight(latest((d) => { d.figures.readable = false; }))!.noSlip, lastWords.unread);
  assert.equal(lastFlight(loadInsights('none')), null);
});

test('the notes: a soft or good landing went well, a firm or hard one is not said there, and one of each at most', () => {
  const notes = (view: Insights) => lastFlight(view)!.notes.map((n) => `${n.name} ${n.text}`);
  assert.deepEqual(notes(latest()), ['Went well. 1.24 G and 150 ft/min, a good landing.', 'To try. Slow a little earlier, before the glide path.']);
  assert.deepEqual(notes(landed('hard', 1.92, 640)), ['To try. Slow a little earlier, before the glide path.']);
});

test('imported hours alone, and how the page is measured', () => {
  assert.match(importedSay({ ...loadInsights('imported').imported!, onlineMinutes: 60 }), /^1 hour online before your first flight with wayPoint\./);
  const { measure } = howHome(latest());
  assert.match(measure.method, /^Your usual is from the 10 to 20 values before this flight\..*Your first 10 flights stand beside your last 10\. "Changed" compares your last 20 values with the 40 before them\. At least 16 must each pass 30 .*Both comparisons take 60 flights with that value on one type\. .*Over all types, first and last 10 need 20 landings\..*in your last 20 flights\. It needs at least 3 misses\. It counts the type flown last\. Under 10 flights on that type, it counts all types\..*touchdown point and centreline only from 1\.0\.16 on\..*G is the highest from just before.*XTWN: hard from/);
  assert.match(measure.footer!, /Never compared with other pilots/);
});

test('risk M: the notes keep every figure', () => {
  const how = (id: Parameters<typeof pageOf>[0]) => pageOf(id, loadInsights('full')).how.measure.method, types = 'on one type. Dispatch to off blocks takes 60 flights in all.';
  const changed = '"Changed" compares your last 20 values with the 40 before them. At least 16 must each pass 30 of the 40, all on one side. The mark goes once you open the answer.';
  const both = `Your first 10 flights stand beside your last 10. ${changed} Both comparisons take 60 flights with that value ${types}`;
  const held: [string, string[]][] = [
    [how('landing'), ["Soft is under 1.2 G, good to 1.5 G, firm to the type's limit.", 'Real recorders take 8 to 16 samples a second. They can be off by up to 0.4 G. So their G can differ from this one.', both]],
    [how('runway'), ['Without the sim\'s touchdown point, as before 1.0.16, the place is "about". The sim then gave one position a second: 240 ft at 140 kt.', `${changed} "Changed" takes 60 flights with that value ${types}`]],
    [how('stable'), ['speed changes by 5 kt or less and spreads by 10 kt or less. Sink is 1,000 ft/min or less and steady within 400.', 'the needles are within half.', `Your first 10 flights stand beside your last 10. This takes 60 flights with that value ${types}`]],
    [how('descent'), [both]], [how('plan'), [both]], [how('evening'), ['kept from 1.0.16 on.', both]],
    [how('night'), ['the sun is more than 6° under the horizon', 'Landings before 1.0.16 have no sim time and are left out.']],
    [how('told'), ['Before 1.0.16 only what was told was kept.', 'Before 1.0.9 nothing was kept.']], [how('atc'), ['Counted from version 1.0.16 on.']],
    [howHome(latest()).measure.method, ['from the 10 to 20 values before this flight. The one or two highest and lowest are left out.', both, 'Over all types, first and last 10 need 20 landings.', 'in your last 20 flights. It needs at least 3 misses.', 'Under 10 flights on that type',
      "G is the highest from just before main wheel contact to 2 seconds after.", 'With more than 2° of bank it reads low.', 'Real recorders take 8 to 16 samples a second. They can be off by up to 0.4 G. So their G can differ from this one.', 'Under 1.2 G is soft, up to 1.5 G good, over it firm.']],
  ];
  for (const [said, figures] of held) for (const figure of figures) assert.ok(said.includes(figure), `${figure} is not in: ${said}`);
});
