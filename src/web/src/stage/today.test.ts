// Nothing of today's cruise is lost: each of its values, rows, readings and gates stands on the new page, on the line or in a list, with the same
// figure. What can't be opened yet is told with the task that does it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { flightBand } from '../flightBand.ts';
import type { Text } from '../flightScreen.ts';
import { openLeg } from '../openLeg.ts';
import type { Snapshot, Value } from '../state.ts';
import { load } from '../testing/snapshots.ts';
import { values as map } from '../wire/values/index.ts';
import { stageModel, type StageDrawing } from './model.ts';
import { cruiseToday, type TodayRow } from './todayMap.ts';

/** What stands on today's page: its key, its words, and whether it could be read. */
interface Item { key: string; text: string; read: boolean; why?: string }
const words = (v: Text[] | null) => (v ?? []).map((t) => [t.text, t.unit].filter(Boolean).join(' ')).join(' ');
function today(s: Snapshot, lost: boolean): Item[] {
  const leg = openLeg(s, lost), view = leg.instrument?.view;
  return [
    ...leg.values.flatMap((v): Item[] => [
      { key: `value ${v.key}`, text: words(v.value), read: !!v.value, why: v.plan ?? v.flag },
      ...(v.value && v.plan ? [{ key: `under ${v.key}`, text: v.plan, read: true }] : []),
    ]),
    ...leg.also.map((r): Item => ({ key: `row ${r.key}`, text: r.value ?? '', read: true })),
    ...(leg.here ?? []).map((v): Item => ({ key: `here ${v.key}`, text: words(v.value), read: !!v.value })),
    ...(leg.instrument?.ias == null ? [] : [{ key: 'drawing ias', text: String(leg.instrument.ias), read: true }]),
    ...(leg.instrument?.mach ? [{ key: 'drawing mach', text: leg.instrument.mach, read: true }] : []),
    ...(view?.kind === 'route' && view.marks.length ? [{ key: 'drawing points', text: '', read: true }] : []),
    // On the new page an old ground speed gives no minutes.
    ...(leg.warn ? [{ key: 'say warning', text: s.sim.state === 'paused' ? leg.say!.replace(/ in about \d+ min/, '') : leg.say!, read: true }] : []),
    ...flightBand(s, lost).gates.map((g): Item => ({ key: `gate ${g.id}`, text: g.at?.slice(11, 16) ?? '', read: !!g.at })),
    { key: 'about a gate', text: '', read: true },
  ];
}

/** What the new page has under an id, where: on the screen, on the line, in a list. */
function found(d: StageDrawing, key: string, { wires, at }: TodayRow): string[] {
  const has = (id: string) => wires.includes(id), rows = d.values.flatMap((v) => v.more.rows).filter((r) => has(r.wire)).map((r) => r.text);
  if (at === 'list') return rows;
  if (at === 'line') return d.line.nodes.filter((n) => `gate ${n.id}` === key).map((n) => n.time?.at.slice(11, 16) ?? n.note ?? '');
  return [
    ...(has('say.text') && d.sentence ? [d.sentence.text] : []),
    // The wind's direction is its arrow, and in words in its list.
    ...d.values.flatMap((v) => [...(has(v.wire) ? [[v.figure, v.unit, v.sign].filter(Boolean).join(' '), ...v.more.rows.filter((r) => r.wire === v.wire).map((r) => r.text)] : []), ...(v.under && has(v.under.wire) ? [v.under.text] : [])]),
  ];
}
const numbers = (text: string) => text.match(/\d[\d,.:]*/g) ?? [];

/** Every key of today without a place on the new page. */
function missing(s: Snapshot, lost: boolean, rows: Record<string, TodayRow> = cruiseToday, also: Item[] = []): string[] {
  const m = stageModel(s, { lost });
  assert.ok(m.built);
  const old = lost || s.sim.state === 'paused', planned = !!s.flight!.plan;
  return [...today(s, lost), ...also].flatMap(({ key, text, read, why }) => {
    const row = rows[key];
    if (!row) return [`${key}: it has no row`];
    if ((row.until && row.at !== 'list') || row.until === 'E1' || (row.freshOnly && old)) return [];
    // A gate ahead without a plan is no stop of the new line: nothing is known of it.
    if (key.startsWith('gate ') && !read && !planned) return [];
    const there = found(m, key, row);
    // One that can't be read has its reason in the list of the stage, or its sign.
    if (!read && !there.length) return m.list.rows.some((r) => r.wire === 'more.why' && !/\d/.test(r.text.replace(why ?? '', ''))) ? [] : [`${key}: it can't be read, and nothing says why`];
    if (!there.length) return [`${key}: it is not on the new page`];
    const said = numbers(there.join(' ')), lacks = numbers(text).filter((n) => !said.includes(n));
    return read && lacks.length ? [`${key}: ${lacks.join(' and ')} of "${text}" is not in "${there.join(' | ')}"`] : [];
  });
}

const set = (s: Snapshot, name: string, change: Partial<Value>) => Object.assign((s.values as unknown as Record<string, Value>)[name], change);
const pause = (s: Snapshot) => { s.sim.state = 'paused'; for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') v.state = 'stale'; };
const ways: [name: string, change: (s: Snapshot) => void, lost?: boolean][] = [
  ['as it is', () => {}], ['not placed', (s) => { if (s.flight!.plan) s.flight!.place = { cantTell: 'The aircraft is more than 50 nm from the plan route.' }; }],
  ['nothing of a place', (s) => { s.flight!.place = null; }], ['paused', pause], ['lost', () => {}, true],
  ['the autopilot not seen on', (s) => set(s, 'autopilot', { value: null, state: 'unavailable', reason: 'notDriven' })],
  ['no autopilot', (s) => set(s, 'autopilot', { value: null, state: 'unavailable', reason: 'notReported' })],
  ...['groundSpeed', 'windFrom', 'windSpeed', 'temperature', 'indicatedSpeed'].map((n): [string, (s: Snapshot) => void] => [`no ${n}`, (s) => set(s, n, { value: null, state: 'unavailable', reason: 'notReported' })]),
];
const fixtures = ['vatsim-cruise', 'plan-cruise', 'cruise'] as const;

test('risk 10: every value of today\'s cruise has its place, with the same figure', (t) => {
  const seen = new Set<string>();
  for (const name of fixtures) for (const [how, change, lost = false] of ways) {
    const s = load(name);
    change(s);
    assert.deepEqual(missing(s, lost), [], `${name}, ${how}`);
    for (const { key } of today(s, lost)) seen.add(key);
  }
  assert.deepEqual(Object.keys(cruiseToday).filter((key) => !seen.has(key)), [], 'no row is for something today does not have');
  assert.deepEqual(Object.values(cruiseToday).flatMap((r) => r.wires).filter((w) => !(w in map)), []);
  const waits = Object.entries(cruiseToday).filter(([, r]) => r.until);
  assert.deepEqual(Object.entries(cruiseToday).filter(([, r]) => r.at === 'list' && !r.until).map(([key]) => key), [], 'a list can be opened with a later task only');
  t.diagnostic(`not to be seen yet: ${waits.map(([key, r]) => `${key} (${r.wires.join(', ')}; ${r.until})`).join('; ')}`);
});

test('risk 10: one that has no row, and one that is gone from the page, are found', () => {
  const s = load('vatsim-cruise');
  assert.deepEqual(missing(s, false, cruiseToday, [{ key: 'value planted', text: '1', read: true }]), ['value planted: it has no row']);
  const { 'row track': gone, ...rest } = cruiseToday;
  assert.ok(gone);
  assert.deepEqual(missing(s, false, rest), ['row track: it has no row']);
  assert.deepEqual(missing(s, false, { ...cruiseToday, 'row track': { wires: ['more.taxi'], at: 'list', until: 'B4' } }), ['row track: it is not on the new page']);
  assert.match(missing(s, false, { ...cruiseToday, 'row air': { wires: ['more.track'], at: 'list', until: 'B4' } })[0], /^row air: 16 of/);
});

test('risk 11: a row whose reading is not there has the reason and no figure', () => {
  const gone: [names: string[], label: string][] = [[['groundSpeed'], 'Ground speed'], [['windFrom'], 'Wind'], [['windSpeed'], 'Wind'], [['temperature'], 'Outside air'], [['indicatedSpeed'], 'IAS'], [['pressureAltitude', 'altitude'], 'Level']];
  for (const [names, label] of gone) for (const value of [null, 77777]) {
    const s = load('vatsim-cruise');
    for (const n of names) set(s, n, { state: 'unavailable', value });
    const m = stageModel(s, { lost: false });
    assert.ok(m.built);
    const rows = m.list.rows.filter((r) => r.label.startsWith(label));
    assert.deepEqual(rows, [{ wire: 'more.why', label: `${label}, not read now`, text: "The aircraft doesn't report it." }]);
    assert.doesNotMatch(JSON.stringify([m.values, m.list]), /77,?777/);
  }
  for (const value of [null, true]) for (const reason of ['notDriven', 'notReported']) {
    const s = load('vatsim-cruise');
    set(s, 'autopilot', { state: 'unavailable', value, reason });
    const m = stageModel(s, { lost: false });
    assert.ok(m.built);
    assert.doesNotMatch(m.list.rows.find((r) => r.wire === 'air.autopilot')!.text, /^(On|Off)/);
  }
});

test('the stage\'s list goes with the large value, and stays where no value is left', () => {
  const s = load('vatsim-cruise'), whole = stageModel(s, { lost: false });
  assert.ok(whole.built);
  assert.deepEqual([whole.values[0].more.title, whole.values[0].more.rows[0]], ['Cruise', { wire: 'more.togo.in', label: 'To go', text: 'in 15 min' }]);
  assert.deepEqual(whole.values.slice(1).map((v) => v.more.title), ['Level', 'IAS', 'Ground speed', 'Wind', 'Fuel', 'Landing']);
  for (const v of whole.values) assert.ok(['more.source', 'more.method'].every((w) => v.more.rows.some((r) => r.wire === w)), v.label);

  s.flight!.place = { cantTell: 'The aircraft is more than 50 nm from the plan route.' };
  const off = stageModel(s, { lost: false });
  assert.ok(off.built);
  assert.deepEqual([off.values[0].wire, off.values[0].more.title], ['air.level', 'Cruise']);
  assert.deepEqual(off.values[0].more.rows.find((r) => r.wire === 'more.why'), { wire: 'more.why', label: 'To go, not read now', text: 'The aircraft is more than 50 nm from the plan route.' });

  const bare = load('cruise');
  for (const n of Object.keys(bare.values)) set(bare, n, { state: 'unavailable', value: null, reason: 'notReported' });
  const none = stageModel(bare, { lost: false });
  assert.ok(none.built);
  assert.deepEqual([none.values.length, none.list.title, none.list.rows.filter((r) => r.wire === 'more.why').length], [0, 'Cruise', 5]);
});
