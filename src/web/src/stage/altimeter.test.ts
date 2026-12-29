// The altimeter beside the level and in the taxi: what it is set to, "not read" wherever nobody can say, what to set where it is wrong, and
// what is more urgent. Then the climb after a go-around.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { AltimeterSetting, Snapshot, StageId, Value } from '../state.ts';
import { awayViews } from '../testing/awayViews.ts';
import { unsaved } from '../testing/missingViews.ts';
import { load } from '../testing/snapshots.ts';
import { around, calling, droppedOut, setting, stageViews } from '../testing/stageViews.ts';
import { file, pageFiles } from '../testing/wire.ts';
import { stageModel, type StageDrawing } from './model.ts';

const draw = (s: Snapshot, lost = false): StageDrawing => { const m = stageModel(s, { lost }); assert.ok(m.built); return m; };
const { stages } = stageViews;
/** What stands beside "Level", or beside "Altimeter" in the taxi. */
const beside = (d: StageDrawing): string => {
  const v = d.values.find((x) => x.wire === 'txo.alt'), tag = d.values.find((x) => x.wire === 'air.level')?.tag;
  return v ? [v.tag?.text, v.figure ?? v.sign, v.unit].filter(Boolean).join(' ') : tag?.text ?? '';
};
const inches = { qnhHpa: 1011, qnhInHg: 29.85 };
const pause = (s: Snapshot) => { s.sim.state = 'paused'; for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') v.state = 'stale'; return s; };
const wrong = (s: Snapshot, which: AltimeterSetting['wrong'] = 'setStandard') => setting(s, { wrong: which });

test('E4.1: the setting stands beside the level and in the taxi, in the unit of the airport', () => {
  const cases: [Partial<AltimeterSetting>, air: string, taxi: string][] = [
    [{ hpa: 1013.2, kind: 'std' }, 'STD', 'STD 1013'], [{ hpa: 1012.6 }, 'QNH 1013', 'QNH 1013'], [{ hpa: 990, kind: 'qfe' }, 'QFE 990', 'QFE 990'], [{ hpa: 1001, kind: 'other' }, '1001 hPa', '1001 hPa'],
    [{ hpa: 1013.2, kind: 'std', ...inches }, 'STD', 'STD 29.92'], [{ hpa: 1010.8, ...inches }, 'QNH 29.85', 'QNH 29.85'], [{ hpa: 965.1, kind: 'qfe', ...inches }, 'QFE 28.50', 'QFE 28.50'], [{ hpa: 999, kind: 'other', ...inches }, '29.50 inHg', '29.50 inHg'],
  ];
  for (const [a, air, taxi] of cases) {
    for (const view of ['climb', 'descent', 'approach'] as const) assert.equal(beside(draw(setting(stages[view]()[0], a))), air, view);
    assert.equal(beside(draw(setting(stages.taxiOut()[0], a))), taxi);
  }
  // Every step of a knob in inches reads as it is set, from the tenth of a hPa the core sends.
  for (let n = 2800; n <= 3100; n++) assert.equal(beside(draw(setting(stages.taxiOut()[0], { hpa: Math.round(n * 0.338639 * 10) / 10, ...inches }))), `QNH ${(n / 100).toFixed(2)}`);
});

test('E4.2: a wrong one turns its tag amber with its sign, and the sentence says what to set and why', () => {
  const said = (s: Snapshot) => { const d = draw(s), tag = d.values.find((v) => v.wire === 'air.level')!.tag!; return [tag.text, tag.tone, tag.icon, d.sentence!.tone, d.sentence!.text]; };
  assert.deepEqual(said(wrong(stages.climb()[0])), ['QNH 1013', 'caution', 'gauge', 'caution', 'Set standard. You are above the transition level.']);
  assert.deepEqual(said(setting(stages.descent()[0], { hpa: 1013.2, kind: 'std', wrong: 'setQnh', qnhHpa: 1002 })), ['STD', 'caution', 'gauge', 'caution', 'Set QNH 1002. You are below the transition level.']);
  assert.deepEqual(said(setting(stages.descent()[0], { hpa: 1013.2, kind: 'std', wrong: 'setQnh', ...inches })).at(-1), 'Set QNH 29.85. You are below the transition level.');
  assert.equal(draw(setting(stages.climb()[0], {})).values[0].tag!.tone, undefined, 'one that is right is no caution');
  // The words of the notification, so that both say one thing.
  const core = file('src/WayPoint.Core/Session/FlightSession.Altimeter.cs');
  for (const text of ['Set standard. You are above the transition level.', '. You are below the transition level.']) assert.ok(core.includes(text), text);
});

test('E4.3, risk 1: not followed, not read or old, it says "not read" in every stage, muted, with the reason in its list, and warns of nothing', () => {
  const views: [string, () => Snapshot][] = [...(['taxiOut', 'climb', 'descent', 'approach', 'around'] as const).map((v): [string, () => Snapshot] => [v, () => stages[v]()[0]]),
    ['cruise', () => load('vatsim-cruise')], ['no plan', () => load('cruise')], ['stage not told', () => load('climb-by-itself')], ['away', () => awayViews.away()[0]]];
  const unread: [string, (s: Snapshot) => Snapshot, lost?: boolean][] = [
    ['not followed', (s) => { delete s.flight!.altimeter; return s; }], ['paused', (s) => pause(wrong(s))], ['silent', (s) => { wrong(s).sim.state = 'noData'; return s; }], ['lost', (s) => wrong(s), true],
  ];
  for (const [name, make] of views) for (const [how, change, lost] of unread) {
    const d = draw(change(make()), lost), v = d.values.find((x) => x.wire === 'txo.alt') ?? d.values.find((x) => x.wire === 'air.level');
    assert.ok(v, `${name}, ${how}: its place is there`);
    assert.equal(beside(d), 'not read', `${name}, ${how}`);
    if (v.wire === 'air.level') assert.deepEqual([v.tag!.muted, v.tag!.tone, v.tag!.icon], [true, undefined, undefined], `${name}, ${how}`);
    assert.doesNotMatch(d.sentence?.text ?? '', /Set (standard|QNH)/, `${name}, ${how}`);
    const why = v.more.rows.filter((r) => r.wire === 'more.why' && /^Altimeter/.test(r.label));
    assert.equal(why.length, 1, `${name}, ${how}: one reason`);
    assert.doesNotMatch(why[0].text, /\d/);
  }
});

test('a wrong one says in the list what to set, whatever has the sentence, and one that is right says nothing of it', () => {
  const rows = (s: Snapshot) => draw(s).values.find((v) => v.wire === 'air.level')!.more.rows.filter((r) => r.wire === 'air.wrongalt').map((r) => r.text);
  assert.deepEqual(rows(wrong(calling(load('vatsim-cruise')))), ['Set standard. You are above the transition level.']);
  assert.deepEqual(rows(wrong(unsaved(load('vatsim-cruise')))), ['Set standard. You are above the transition level.']);
  assert.deepEqual(rows(setting(load('vatsim-cruise'), {})), []);
  const opened = draw(setting(stages.taxiOut()[0], {})).values.find((v) => v.wire === 'txo.alt')!.more.rows;
  assert.deepEqual([opened.at(-1)!.text, opened.some((r) => r.label === 'Read from')], ["The sim's altimeter setting. wayPoint reads it and never sets it.", false]);
});

test('the plan\'s level that gives way to a caution on a phone is in the list of Level', () => {
  for (const view of ['climb', 'descent'] as const) {
    const v = draw(wrong(stages[view]()[0])).values.find((x) => x.wire === 'air.level')!, here = /^plan (.+) here$/.exec(v.under?.text ?? '')?.[1];
    assert.ok(here, view);
    assert.deepEqual(v.more.rows.filter((r) => r.label === 'Plan here').map((r) => [r.text, r.tag]), [[here, 'plan']], view);
  }
});

test('risk 1: with no level to read the setting is in the list of the stage, once', () => {
  for (const [change, text] of [[(s: Snapshot) => setting(s, { hpa: 1013.2, kind: 'std' }), 'STD'], [(s: Snapshot) => { delete s.flight!.altimeter; return s; }, 'not read']] as const) for (const view of ['climb', 'descent', 'approach'] as const) {
    const s = change(stages[view]()[0]);
    for (const id of ['altitude', 'pressureAltitude'] as const) Object.assign(s.values[id] as Value, { state: 'unavailable', value: null });
    const d = draw(s);
    assert.ok(!d.values.some((v) => v.wire === 'air.level'), view);
    assert.deepEqual(d.values[0].more.rows.filter((r) => r.label === 'Altimeter').map((r) => r.text), [text], view);
  }
  assert.equal(draw(setting(stages.climb()[0], {})).list.rows.filter((r) => r.label === 'Altimeter').length, 0);
});

test('E4.4: wayPoint sets nothing: no press is added, and none is on the way in the code', () => {
  for (const view of ['climb', 'descent', 'taxiOut'] as const) {
    const presses = (d: StageDrawing) => JSON.stringify([d.buttons, d.step ?? null, d.values.map((v) => v.more.presses ?? null)]);
    assert.equal(presses(draw(wrong(stages[view]()[0]))), presses(draw(setting(stages[view]()[0], {}))), view);
  }
  for (const [path, text] of pageFiles('stage/').filter(([p]) => /altimeter\.ts$/.test(p))) assert.doesNotMatch(text, /press|args|fetch/, path);
});

test('risk 2: what failed, an ask, a call and a lost network come before it; the warning on the route and a plain line do not', () => {
  const both = (s: Snapshot) => { const d = draw(wrong(s)); return [d.sentence!.tone, d.sentence!.text, ...(d.step?.questions ?? []).map((q) => q.sentence.text)]; };
  const cruise = () => load('vatsim-cruise'), alt = 'Set standard. You are above the transition level.';
  const first: [string, Snapshot, string][] = [
    ['a flight that is not saved', unsaved(cruise()), 'failed'], ['an ask', awayViews.asked()[0], 'turn'], ['a step of a time away that waits', awayViews.leave()[0], 'turn'],
    ['a call', calling(cruise()), 'turn'], ['a lost network', droppedOut(cruise()), 'caution'],
  ];
  for (const [name, s, tone] of first) {
    const without = draw(structuredClone(s)).sentence!, now = both(s);
    assert.deepEqual(now.slice(0, 2), [tone, without.text], name);
    assert.equal(draw(wrong(s)).values.find((v) => v.wire === 'air.level')!.tag!.tone, 'caution', `${name}: its tag stays amber`);
  }
  assert.ok(cruise().flight!.warning, 'there is a warning on the route');
  assert.deepEqual(both(cruise()), ['caution', alt]);
  assert.deepEqual(both(stages.climb()[0]), ['caution', alt]);
  const away = awayViews.away()[0];
  assert.equal(draw(away).sentence!.tone, 'plain');
  assert.deepEqual(both(away).slice(0, 2), ['caution', alt]);
});

// ---- E4.5, the climb after a go-around

const under = (d: StageDrawing) => d.values.find((v) => v.wire === 'air.level')?.under?.text ?? '';
/** The core's stages as it sends them: each once, in the order they last began. */
const flown = (s: Snapshot, ...ids: StageId[]) => {
  const order = [...new Set(ids.toReversed())].reverse();
  s.stage.id = ids.at(-1)!;
  s.flight!.stages = order.map((id, i) => ({ id, at: new Date(Date.parse(s.now) - (order.length - i) * 60000).toISOString(), repeat: ids.filter((x) => x === id).length > 1 }));
  return s;
};
const UP = ['prepare', 'taxiOut', 'climb', 'cruise'] as const;
const at = (...ids: StageId[]) => { const s = load('vatsim-approach'); if (ids.at(-1) === 'climb') (s.values.verticalSpeed as Value).value = 2000; s.flight!.plan!.initialAltitudeFt = 25000; Object.assign(s.flight!.place!, { plannedLevelFt: null }); return flown(s, ...ids); };

test('E4.5: a go-around is said, and the plan\'s first level does not stand under the level', () => {
  const d = draw(at(...UP, 'descent', 'approach', 'climb'));
  assert.deepEqual([d.sentence!.tone, d.sentence!.text, under(d)], ['plain', 'Going around.', '']);
  assert.equal(draw(at(...UP, 'descent', 'approach', 'climb', 'descent', 'approach', 'climb')).sentence!.text, 'Going around.', 'the second one too');
  assert.equal(draw(around(load('vatsim-approach'))).sentence!.text, 'Going around.');
  // A page opened in the middle of it has the core's stages like any other.
  assert.equal(draw(structuredClone(at(...UP, 'descent', 'approach', 'climb'))).sentence!.text, 'Going around.');
  assert.match(draw(wrong(at(...UP, 'descent', 'approach', 'climb'))).sentence!.text, /^Set standard/, 'a caution comes before it');
});

test('E4.5: down again in a short circuit it is no longer said, though the core still calls it the climb', () => {
  const rate = (n: number) => { const s = at(...UP, 'descent', 'approach', 'climb'); (s.values.verticalSpeed as Value).value = n; return draw(s).sentence; };
  assert.equal(rate(0)!.text, 'Going around.');
  assert.doesNotMatch(JSON.stringify(rate(-700)), /Going around|Top of climb/);
});

test('E4.5: it ends when the descent goes on or the level is held, and nothing else is called one', () => {
  const cases: [string, Snapshot, plan: string][] = [
    ['the descent goes on', at(...UP, 'descent', 'approach', 'climb', 'descent'), ''], ['the level is held', at(...UP, 'descent', 'approach', 'climb', 'cruise'), 'plan FL250'],
    ['a diversion: it held its level and climbs on to another airport', at(...UP, 'descent', 'approach', 'climb', 'cruise', 'climb'), 'plan FL250'],
    ['a step climb in cruise', at(...UP, 'climb'), 'plan FL250'], ['the first climb', at('prepare', 'taxiOut', 'climb'), 'plan FL250'],
    ['a level-off in the descent', at(...UP, 'descent'), ''], ['back up from the descent before an approach', at(...UP, 'descent', 'climb'), 'plan FL250'],
    ['another take-off after a landing', at(...UP, 'descent', 'approach', 'taxiIn', 'climb'), 'plan FL250'],
  ];
  const unseen = at(...UP, 'descent', 'approach', 'climb');
  unseen.flight!.stages.at(-1)!.at = null;
  cases.push(['a climb nobody saw begin', unseen, 'plan FL250']);
  for (const [name, s, plan] of cases) {
    const d = draw(s);
    assert.doesNotMatch(JSON.stringify(d.sentence), /Going around/, name);
    assert.equal(under(d), plan, name);
  }
});
