// Nothing of today's flight is lost: each value, row, reading and gate of a stage stands on the new page, on the line or in a list, with the same
// figure. What can't be opened yet is told with the task that does it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { briefBox } from '../brief.ts';
import { flightBand, gateRows } from '../flightBand.ts';
import { legSector } from '../flightPage.ts';
import type { Text } from '../flightScreen.ts';
import { passShown } from '../flyModel.ts';
import { level, openLeg } from '../openLeg.ts';
import type { SectorWeather, Snapshot, StageId, Value } from '../state.ts';
import { load } from '../testing/snapshots.ts';
import { durationText } from '../wire/format.ts';
import { presses } from '../wire/presses/index.ts';
import { values as map } from '../wire/values/index.ts';
import { footOf } from './foot.ts';
import { interruptedOf } from './interrupted.ts';
import { endsOf } from './light.ts';
import { stageModel, type StageDrawing } from './model.ts';
import { flightToday, type TodayRow } from './todayMap.ts';

Object.assign(globalThis, { __TABLET__: false });
/** What stands on today's page: its key, its words, and whether it could be read. */
interface Item { key: string; text: string; read: boolean; why?: string; of?: string; /** All its words are there, not only its figures. */ whole?: true; /** It carries the tag of the plan. */ plan?: true }
const words = (v: Text[] | null) => (v ?? []).map((t) => [t.text, t.unit].filter(Boolean).join(' ')).join(' ');
function today(s: Snapshot, lost: boolean): Item[] {
  const leg = openLeg(s, lost), view = leg.instrument?.view;
  // The wind of the sim, where no report tells the airport's, is another value than the report's.
  const keyOf = (v: { key: string; label: string }) => (v.label === 'Wind here' ? 'windHere' : v.key);
  const sector = legSector(leg, s, lost), whole = true, brief = briefBox(s, []);
  return [
    // The boarding pass: the plan can be read once more.
    ...(passShown(s) && s.flight!.plan ? [{ key: 'pass again', text: 'Read plan again', read: true, whole } as const, ...passOf(s.flight!.plan)] : []),
    ...(!brief ? [] : [
      ...(brief.lines ?? []).flatMap((l): Item[] => [{ key: 'brief line', text: `${l.before ?? ''}${l.strong ?? ''}${l.text}`, read: true, whole }, ...(l.more ?? []).map((text): Item => ({ key: 'brief more', text, read: true, whole }))]),
      ...brief.rows.map((r): Item => ({ key: 'brief row', text: `${r.label} ${r.value}`, read: true, whole })), ...(brief.foot ? [{ key: 'brief read', text: brief.foot, read: true, whole } as const] : []), ...(brief.ofp ? [{ key: 'link ofp', text: brief.ofp, read: true, whole } as const, { key: 'link ofp foot', text: brief.ofp, read: true, whole } as const] : []),
    ]),
    ...(!sector ? [] : [
      ...sector.lines.map((l): Item => ({ key: l.strong ? 'sector warning' : 'sector said', text: `${l.strong ?? ''}${l.text}`, read: true, whole })),
      ...(sector.until ? [{ key: 'sector until', text: sector.until, read: true, whole } as const] : []), ...(sector.foot ? [{ key: 'sector read', text: s.flight?.sector?.read === 'part' ? 'Real-world SIGMETs Not all were read. There may be more warnings.' : sector.foot, read: true, whole } as const] : []), ...(sector.more ? [{ key: 'sector more', text: sector.more, read: true, whole } as const] : []),
      ...sector.rows.filter((r) => r.key.startsWith('plan')).map((r): Item => ({ key: 'sector wind', text: `${r.label} ${r.value || 'not on the plan'}`, read: true, whole, ...(r.state === 'plan' && { plan: true }) })),
    ]),
    ...leg.values.flatMap((v): Item[] => [
      { key: `value ${keyOf(v)}`, text: words(v.value), read: !!v.value, why: v.plan ?? v.flag },
      ...(v.value && v.plan ? [{ key: `under ${keyOf(v)}`, text: v.plan, read: true }] : []),
      ...(v.value && v.also ? [{ key: `also ${v.key}`, text: v.also, read: true }] : []),
    ]),
    ...leg.also.map((r): Item => ({ key: `row ${r.key}`, text: r.value ?? '', read: true })),
    ...(leg.here ?? []).map((v): Item => ({ key: `here ${v.key}`, text: words(v.value), read: !!v.value })),
    ...(leg.instrument?.ias == null ? [] : [{ key: 'drawing ias', text: String(Math.round(leg.instrument.ias)), read: true }]),
    ...(leg.instrument?.mach ? [{ key: 'drawing mach', text: leg.instrument.mach, read: true }] : []),
    ...(view?.kind === 'route' && view.marks.length ? [{ key: 'drawing points', text: view.marks.map((p) => `${p.ident} ${Math.round(p.nm)}`).join(' '), read: true }] : []),
    ...(view?.kind === 'path' && view.levels.length ? [{ key: 'drawing points', text: view.levels.map((p) => `${Math.round(p.nm)} ${level(p.ft)}`).join(' '), read: true }] : []),
    ...(view?.kind === 'climb' ? [...(view.hereFt === null ? [] : [{ key: 'drawing here', text: level(view.hereFt)!, read: true }]), ...(view.topFt === null ? [] : [{ key: 'drawing top', text: level(view.topFt)!, read: true }])] : []),
    ...(view?.kind === 'runway' && view.runway ? [{ key: 'drawing runway', text: view.runway, read: true }, ...(view.wind === null ? [] : [{ key: 'drawing wind', text: '', read: true }])] : []),
    ...(view?.kind === 'stand' ? view.services.map((v): Item => ({ key: `drawing ${v.id}`, text: v.count ? [v.count.now, v.count.plan].join(' ') : '', read: v.state !== 'cantTell' })) : []),
    ...(leg.leg === 'prepare' && leg.say ? [{ key: 'say stand', text: '', read: true }] : []),
    // On the new page an old ground speed gives no minutes.
    ...(leg.warn ? [{ key: 'say warning', text: s.sim.state === 'paused' ? leg.say!.replace(/ in about \d+ min/, '') : leg.say!, read: true }] : []),
    ...flightBand(s, lost).gates.flatMap((g): Item[] => [
      { key: `gate ${g.id}`, text: g.at?.slice(11, 16) ?? '', read: !!g.at },
      { key: 'about a gate', of: g.id, text: gateRows(g).map((r) => r.at?.slice(11, 16) ?? r.words).join(' '), read: !!g.at || g.state !== 'todo' && g.state !== 'next' },
    ]),
  ];
}

/** Its head and its middle, as the page before drew them. */
function passOf({ paxCount, times: { takeOff, landing } }: NonNullable<NonNullable<Snapshot['flight']>['plan']>): Item[] {
  const item = { read: true, whole: true, plan: true } as const;
  return [
    ...(takeOff && landing ? [{ ...item, key: 'pass time', text: durationText(Date.parse(landing) - Date.parse(takeOff)) }] : []),
    ...(paxCount == null ? [] : [{ ...item, key: 'pass aboard', text: `Passengers ${paxCount}` }]),
  ];
}

const TIMED: Partial<Record<string, string>> = { 'gate off': 'std.off', 'gate to': 'txo.toff', 'gate tod': 'air.tod', 'gate ld': 'air.eta', 'gate on': 'txi.onb' };
type Drawing = StageDrawing & { stage: Parameters<typeof footOf>[1] };
/** The airport of the stage alone: the other one's equal figure is no place. */
const footThere = (s: Snapshot, lost: boolean, d: Drawing) => footOf(s, d.stage, d.line, endsOf(s, null, null), { from: null, to: null }, { lost, top: d.values }).filter((a) => a.first);
/** What the new page has under an id, where: on the screen, on the line, in a list. */
function found(s: Snapshot, lost: boolean, d: Drawing, key: string, { wires, at }: TodayRow, of?: string): string[] {
  if (of) return (d.stops[of]?.rows ?? []).filter((r) => wires.includes(r.wire)).map((r) => r.text);
  const has = (id: string) => wires.includes(id), rows = d.values.flatMap((v) => v.more.rows).filter((r) => has(r.wire)).map((r) => `${r.label} ${r.text}${r.tag === 'plan' ? ' plan' : ''}`);
  // "of 120" beside the count is the plan's figure, and the list does not say it again.
  const [counted, name] = { 'pass aboard': ['std.pax', 'Passengers'], 'value blockFuel': ['std.fuel', 'Block fuel'] }[key] ?? [], ofAll = d.values.find((v) => v.wire === counted)?.unit;
  if (ofAll?.startsWith('of ')) return [`${name} ${ofAll.slice('of '.length)} plan`];
  if (at === 'link') return key.endsWith('foot') ? footThere(s, lost, d).flatMap((a) => a.list.ofp?.href ?? []) : d.values.flatMap((v) => v.more.ofp?.href ?? []);
  if (at === 'press') return d.values.flatMap((v) => v.more.presses ?? []).filter((p) => has(p.press)).map((p) => p.label);
  if (at === 'list') return rows;
  if (at === 'foot') return footThere(s, lost, d).flatMap((a) => [...a.cells.filter((c) => has(c.wire)).map((c) => `${c.label ?? ''} ${c.text}`), ...a.list.rows.filter((r) => has(r.wire ?? '')).map((r) => `${r.label} ${r.text}`)]);
  // The time of a gate stands once: with its value, or on the line where no value has it.
  const timed = d.values.find((v) => v.wire === TIMED[key] && /\d\d:\d\d/.test(`${v.figure} ${v.under?.text}`));
  if (timed) return [`${timed.figure} ${timed.under?.text ?? ''}`];
  // One that is moved with the flight has the plan's time in its list.
  if (at === 'line') return d.line.nodes.filter((n) => `gate ${n.id}` === key).flatMap((n) => [n.time?.at.slice(11, 16) ?? n.note ?? '', ...(n.time?.kind === 'estimate' ? d.stops[n.id].rows.filter((r) => r.label === 'Plan').map((r) => r.text) : [])]);
  return [
    ...(has('say.text') && d.sentence ? [[d.sentence.text, d.sentence.second].join(' ')] : []),
    // The wind's direction is its arrow, and in words in its list.
    ...d.values.flatMap((v) => [...(has(v.wire) ? [[/^Runway /.test(v.label) && v.label, v.figure, v.unit, v.sign].filter(Boolean).join(' '), ...v.more.rows.filter((r) => r.wire === v.wire).map((r) => r.text)] : []), ...(v.under && has(v.under.wire) ? [v.under.text] : [])]),
  ];
}
const numbers = (text: string) => text.match(/\d(?:[\d,.:]*\d)?/g) ?? [];

const stageOf = (s: Snapshot) => s.stage.id as StageId;
/** Every key of today without a place on the new page. */
function missing(s: Snapshot, lost: boolean, rows: Record<string, TodayRow> = flightToday[stageOf(s)]!, also: Item[] = []): string[] {
  const m = stageModel(s, { lost });
  assert.ok(m.built);
  const old = lost || s.sim.state === 'paused', planned = !!s.flight!.plan;
  return [...today(s, lost), ...also].flatMap(({ key, text, read, why, of, whole, plan }) => {
    const row = rows[key];
    if (!row) return [`${key}: it has no row`];
    if (row.until || (row.freshOnly && old)) return [];
    // A gate ahead without a plan is no stop of the new line: nothing is known of it.
    if (/ ?gate/.test(key) && !read && !planned) return [];
    const there = found(s, lost, m, key, row, of);
    // One that can't be read has its reason in the list of the stage, or its sign.
    // That of a report is in the list of its airport.
    if (!read && !there.length && row.at === 'foot' && footThere(s, lost, m).some((a) => a.none && a.list.rows.some((r) => r.wire === 'more.why'))) return [];
    if (!read && !there.length) return m.values.flatMap((v) => v.more.rows).some((r) => r.wire === 'more.why' && !/\d/.test(r.text.replace(why ?? '', ''))) ? [] : [`${key}: it can't be read, and nothing says why`];
    if (!there.length) return [`${key}: it is not on the new page`];
    const bare = (t: string) => t.replace(/[,:]/g, '').toLowerCase();
    if (whole && !there.some((t) => bare(t).includes(bare(text)) && (!plan || t.endsWith(' plan')))) return [`${key}: "${text}" is not in "${there.join(' | ')}"`];
    const said = numbers(there.join(' ')), lacks = numbers(text).filter((n) => !said.includes(n));
    return read && lacks.length ? [`${key}: ${lacks.join(' and ')} of "${text}" is not in "${there.join(' | ')}"`] : [];
  });
}

const set = (s: Snapshot, name: string, change: Partial<Value>) => Object.assign((s.values as unknown as Record<string, Value>)[name], change);
const pause = (s: Snapshot) => { s.sim.state = 'paused'; for (const v of Object.values(s.values) as Value[]) if (v.state === 'ok') v.state = 'stale'; };
const ways: [name: string, change: (s: Snapshot) => void, lost?: boolean][] = [
  ['as it is', () => {}], ['not placed', (s) => { if (s.flight!.plan) s.flight!.place = { cantTell: 'The aircraft is more than 50 NM from the planned route.' }; }],
  ['nothing of a place', (s) => { s.flight!.place = null; }], ['paused', pause], ['lost', () => {}, true],
  ['the autopilot not seen on', (s) => set(s, 'autopilot', { value: null, state: 'unavailable', reason: 'notDriven' })],
  ['no autopilot', (s) => set(s, 'autopilot', { value: null, state: 'unavailable', reason: 'notReported' })],
  ['a report with inches', (s) => { const w = s.flight!.weather; for (const end of [w?.departure, w?.arrival]) if (end?.report) end.report.qnhInHg = 29.8; }],
  ['no report', (s) => { s.flight!.weather = null; }], ['no network', (s) => { s.flight!.network = null; }],
  ['no runway at all', (s) => { s.flight!.network = null; if (s.flight!.plan) Object.assign(s.flight!.plan, { originRunway: null, destinationRunway: null }); }],
  ...['groundSpeed', 'windFrom', 'windSpeed', 'temperature', 'indicatedSpeed', 'verticalSpeed', 'flaps', 'flapName'].map((n): [string, (s: Snapshot) => void] => [`no ${n}`, (s) => set(s, n, { value: null, state: 'unavailable', reason: 'notReported' })]),
];
/** What the sector ahead can have beside what the examples have. */
const withSector = (change: (of: SectorWeather) => void) => (s: Snapshot) => { if (s.flight!.sector) change(s.flight!.sector); };
const storm: SectorWeather['warnings'][number] = { kind: 'storms', near: null, aheadNm: 62, from: '2026-01-10T11:00:00+00:00', until: '2026-01-10T15:00:00+00:00', topFt: null, levelTold: false };
const moreWarnings = (s: Snapshot) => { const all = s.flight!.brief?.lines, l = all?.find((x) => x.id === 'warnings') ?? all?.[0]; if (l) l.more = ['Thunderstorms near XAAAF, about 10:40Z, up to FL380.', 'Severe turbulence near XAAAG, about 10:42Z, level not told.']; };
ways.push(
  ['a second warning', withSector((of) => { of.warnings.push(storm); })], ['no wind on the plan', withSector((of) => { of.winds[0].kt = null; of.more = 4; })],
  ...(['none', 'part', 'over', 'whole'] as const).map((read): [string, (s: Snapshot) => void] => [`warnings read: ${read}`, withSector((of) => { of.read = read; of.warnings = []; if (read === 'none') of.readAt = null; })]),
  ['more warnings in the brief', moreWarnings], ['the brief as figures', (s) => { s.setup.briefFigures = true; }],
  ['the sector lost', withSector((of) => { of.warnings.push(storm); }), true], ['no sector', (s) => { s.flight!.sector = null; }],
);
const fixtures = [
  'plan-loading', 'vatsim-connected', 'vatsim-ready', 'prepare', 'vatsim-taxi-out', 'plan-taxi-out', 'taxi-out', 'vatsim-climb', 'plan-climb', 'climb', 'climb-by-itself', 'vatsim-cruise', 'plan-cruise', 'cruise',
  'vatsim-descent', 'plan-descent', 'descent', 'vatsim-approach', 'plan-approach', 'approach', 'vatsim-taxi-in', 'plan-taxi-in', 'taxi-in',
] as const;

test('risk 4: every value of today has its place in every stage, with a plan and without one, with the same figure', (t) => {
  const seen = new Set<string>();
  for (const name of fixtures) for (const [how, change, lost = false] of ways) {
    const s = load(name);
    change(s);
    assert.deepEqual(missing(s, lost), [], `${name}, ${how}`);
    for (const { key } of today(s, lost)) seen.add(`${stageOf(s)} ${key}`);
  }
  const rows = Object.entries(flightToday).flatMap(([stage, of]) => Object.entries(of).map(([key, r]) => [`${stage} ${key}`, r] as const));
  assert.deepEqual(rows.map(([key]) => key).filter((key) => !seen.has(key)), [], 'no row is for something today does not have');
  assert.deepEqual(rows.flatMap(([, r]) => r.wires).filter((w) => !(w in map) && !(w in presses)), []);
  const waits = rows.filter(([, r]) => r.until);
  t.diagnostic(`not to be seen yet: ${waits.map(([key, r]) => `${key} (${r.wires.join(', ')}; ${r.until})`).join('; ')}`);
});

test('an interrupted flight keeps what today has beside its last values, with the same figures', () => {
  for (const name of ['interrupted-sim-closed', 'interrupted-restart', 'resume-waiting'] as const) {
    const s = load(name), rows = interruptedOf(s, { lost: false })!.values[0].more.rows;
    for (const [key, wire] of [['air', 'more.air'], ['flown', 'more.flown'], ['track', 'more.track']] as const) {
      const was = openLeg(s, false).also.find((r) => r.key === key)!;
      assert.deepEqual(rows.filter((r) => r.wire === wire).map((r) => r.text), [was.value], `${name}, ${was.label}`);
    }
  }
});

test('risk 10: one that has no row, and one that is gone from the page, are found', () => {
  const s = load('vatsim-cruise');
  assert.deepEqual(missing(s, false, undefined, [{ key: 'value planted', text: '1', read: true }]), ['value planted: it has no row']);
  const cruiseToday = flightToday.cruise!, { 'row track': gone, ...rest } = cruiseToday;
  assert.ok(gone);
  assert.deepEqual(missing(s, false, rest), ['row track: it has no row']);
  assert.deepEqual(missing(s, false, { ...cruiseToday, 'row track': { wires: ['more.taxi'], at: 'list' } }), ['row track: it is not on the new page']);
  assert.match(missing(s, false, { ...cruiseToday, 'row air': { wires: ['more.track'], at: 'list' } })[0], /^row air: 16 of/);
});

test('risk 11: a row whose reading is not there has the reason and no figure', () => {
  const gone: [names: string[], label: string][] = [[['groundSpeed'], 'Ground speed'], [['windFrom'], 'Wind'], [['windSpeed'], 'Wind'], [['temperature'], 'OAT'], [['indicatedSpeed'], 'IAS'], [['pressureAltitude', 'altitude'], 'Level']];
  for (const [names, label] of gone) for (const value of [null, 77777]) {
    const s = load('vatsim-cruise');
    for (const n of names) set(s, n, { state: 'unavailable', value });
    const m = stageModel(s, { lost: false });
    assert.ok(m.built);
    const rows = m.list.rows.filter((r) => r.label.startsWith(label) && r.wire !== 'more.sector.wind');
    assert.deepEqual(rows, [{ wire: 'more.why', label: `${label}, not read now`, text: "The aircraft doesn't report it." }]);
    assert.doesNotMatch(JSON.stringify([m.values, m.list]), /77,?777/);
  }
  for (const value of [null, true]) for (const reason of ['notDriven', 'notReported']) {
    const s = load('vatsim-cruise');
    set(s, 'autopilot', { state: 'unavailable', value, reason });
    const m = stageModel(s, { lost: false });
    assert.ok(m.built);
    assert.doesNotMatch(m.list.rows.find((r) => r.wire === 'air.autopilot')!.text, /^(On|Off)/);
    assert.match(m.list.rows.find((r) => r.wire === 'air.autopilot')!.text, /this aircraft doesn't report it/i);
  }
});

test('the stage\'s list goes with the large value, and stays where no value is left', () => {
  const s = load('vatsim-cruise'), whole = stageModel(s, { lost: false });
  assert.ok(whole.built);
  assert.deepEqual([whole.values[0].more.title, whole.values[0].more.rows[0]], ['Cruise', { wire: 'more.togo.in', label: 'To go', text: 'in about 18 min' }]);
  assert.deepEqual(whole.values.slice(1).map((v) => v.more.title), ['Level', 'IAS', 'Ground speed', 'Wind', 'Fuel', 'Landing']);
  // Read now, a value says only what its name does not: that it is the plan's. How it is read is nobody's question in flight.
  const explains = (v: (typeof whole.values)[number]) => v.more.rows.flatMap((r) => (r.wire === 'more.source' || r.wire === 'more.method' ? [r.label] : []));
  assert.deepEqual(whole.values.map((v) => [v.label, explains(v)]), [
    ['To go', []], ['Level', []], ['IAS', []], ['Ground speed', []], ['Wind', []],
    ['Fuel, plan', ['From the plan']], ['Landing', []],
  ]);
  assert.deepEqual(whole.values.find((v) => v.wire === 'air.fuel')!.more.rows.filter((r) => r.wire === 'more.why'), [{ wire: 'more.why', label: 'Fuel on board, not known', text: "The sim's fuel may not be the aircraft's own." }]);

  s.flight!.place = { cantTell: 'The aircraft is more than 50 NM from the planned route.' };
  const off = stageModel(s, { lost: false });
  assert.ok(off.built);
  assert.deepEqual([off.values[0].wire, off.values[0].more.title], ['air.level', 'Cruise']);
  assert.deepEqual(off.values[0].more.rows.find((r) => r.wire === 'more.why'), { wire: 'more.why', label: 'To go, not read now', text: 'The aircraft is more than 50 NM from the planned route.' });

  const bare = load('cruise');
  for (const n of Object.keys(bare.values)) set(bare, n, { state: 'unavailable', value: null, reason: 'notReported' });
  const none = stageModel(bare, { lost: false });
  assert.ok(none.built);
  assert.deepEqual([none.values.length, none.list.title, none.list.rows.filter((r) => r.wire === 'more.why').length], [1, 'Cruise', 5]);
  assert.deepEqual([none.values[0].label, none.values[0].sign], ['Level', 'no reading']);
});
