import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { compose } from '../../../design-system/wallpapers/aircraft/compose.mjs';
import type { Snapshot, StageId, Wallpaper } from './state.ts';
import { aircraftFor, bookedType, phaseFor, place, resolve, resolveKnown, sceneDataUrl, type Phase, type Slot, type Types } from './wallpaperAircraft.ts';

const dir = new URL('../../../design-system/wallpapers/', import.meta.url);
const text = (path: string) => readFileSync(new URL(path, dir), 'utf8');
const slots: Record<string, Slot> = JSON.parse(text('slots.json'));
const types: Types = JSON.parse(text('aircraft/types.json'));
const phases: (Phase | undefined)[] = [undefined, 'climb', 'cruise', 'approach'];
const codes: Record<string, string> = {};
for (const [icao, id] of Object.entries(types.icao)) codes[id] ??= icao;
for (const id of Object.keys(types.aircraft)) codes[id] ??= 'ZZZZ';

test('place and resolve equal compose.mjs for every scene, drawing and phase', () => {
  for (const [scene, slot] of Object.entries(slots)) {
    for (const code of Object.values(codes)) {
      const aircraft = resolve(code, types);
      const drawing = text(`aircraft/${aircraft[slot.view === 'plan' ? 'plan' : 'side'].file}`);
      for (const phase of phases) {
        assert.equal(place({ scene: text(`${scene}.svg`), slot, aircraft, drawing, phase }), compose(scene, code, phase), `${scene} ${code} ${phase}`);
      }
    }
  }
});

test('the parity set holds a contrail, gear, a planform, a trail, a turboprop and a quad', () => {
  const made = (scene: string, id: string, phase?: Phase) => {
    const slot = slots[scene], aircraft = resolve(codes[id] ?? id, types);
    return place({ scene: text(`${scene}.svg`), slot, aircraft, drawing: text(`aircraft/${aircraft[slot.view === 'plan' ? 'plan' : 'side'].file}`), phase });
  };
  assert.match(made('summer-coast', 'b789'), /wp-trail/);
  assert.match(made('winter-dawn', 'b789'), /wp-trail/);
  assert.match(made('night-approach', 'b789'), /id="gear"/);
  assert.ok(!/id="gear"/.test(made('summer-coast', 'b789', 'climb')));
  assert.ok(!/wp-trail/.test(made('chart-lines', 'b789')));
  assert.equal(slots['autumn-hills'].view, 'plan');
  assert.ok(slots['autumn-hills'].trail || slots['stars-at-cruise'].trail);
  assert.ok(!/wp-trail/.test(made('summer-coast', 'C208')));
  assert.equal(resolve('IL96', types).side.exhaust.length, 4);
});

test('resolve: the type, a relative, a family, the fallback', () => {
  for (const [code, id] of [['B739', 'b738'], ['A332', 'a333'], ['DH8C', 'dh8d'], ['C208', 'generic-turboprop'], ['MD82', 'generic-regional'],
    ['IL96', 'generic-quad'], ['B77F', 'generic-widebody'], ['ZZZZ', 'generic-narrowbody'], ['B734', 'generic-narrowbody'], ['BCS3', 'generic-narrowbody'], ['a20n', 'a20n']]) {
    assert.equal(resolve(code, types).id, id, code);
  }
  assert.equal(resolve(null, types).id, types.fallback);
});

test('resolveKnown: the same drawing as resolve, and null where that falls back', () => {
  for (const code of [...Object.keys(types.icao), 'B734', 'BCS3', 'C208', 'IL96', 'a20n']) assert.deepEqual(resolveKnown(code, types), resolve(code, types), code);
  for (const code of ['ZZZZ', 'XTWN', '', null, undefined]) assert.equal(resolveKnown(code, types), null, String(code));
});

test('every slot has its fields and its scene holds the marker', () => {
  for (const [scene, slot] of Object.entries(slots)) {
    assert.ok(['side', 'plan'].includes(slot.view), scene);
    assert.ok(['climb', 'cruise', 'approach'].includes(slot.phase), scene);
    for (const k of ['x', 'y', 'scale', 'heading', 'pitch', 'path', 'contrail'] as const) assert.equal(typeof slot[k], 'number', `${scene} ${k}`);
    assert.equal(typeof slot.colour, 'string');
    assert.ok(text(`${scene}.svg`).includes('<!--aircraft-->'), scene);
  }
});

test('phaseFor maps every stage and null', () => {
  const table: [StageId | null, Phase | undefined][] = [['prepare', undefined], ['taxiOut', undefined], ['climb', 'climb'], ['cruise', 'cruise'],
    ['descent', 'cruise'], ['approach', 'approach'], ['taxiIn', undefined], ['onStand', undefined], [null, undefined]];
  for (const [stage, phase] of table) assert.equal(phaseFor(stage), phase, String(stage));
});

type Flight = NonNullable<Snapshot['flight']>;
const flight = (over: Record<string, unknown> = {}): Snapshot['flight'] => ({
  closed: false, start: { scenario: 'simbriefOffline', from: 'XXXX', to: null, at: '' },
  values: { aircraftType: { value: 'XTWN', source: 'pilot', reason: null } }, plan: null, ...over,
} as unknown as Flight);
const sourced = (source: string | null, value: string | null) => ({ values: { aircraftType: { value, source, reason: null } } });

test('bookedType: the booking or plan only', () => {
  assert.equal(bookedType(flight()), 'XTWN');
  assert.equal(bookedType(flight({ ...sourced('pilot', 'B789'), start: { scenario: 'vamsysOffline', from: 'XXXX', to: null, at: '' } })), 'B789');
  assert.equal(bookedType(flight(sourced('plan', 'A20N'))), 'A20N');
  assert.equal(bookedType(flight({ ...sourced('sim', 'A20N'), plan: { aircraftIcao: ' B789 ' } })), 'B789');
  assert.equal(bookedType(flight(sourced('sim', 'A20N'))), null);
  assert.equal(bookedType(flight({ start: { scenario: 'justFly', from: 'XXXX', to: null, at: '' } })), null);
  assert.equal(bookedType(flight({ start: null })), null);
  assert.equal(bookedType(flight({ closed: true })), null);
  assert.equal(bookedType(flight(sourced('pilot', '  '))), null);
  assert.equal(bookedType(null), null);
});

test('aircraftFor: none on an own picture, with the setting off, locked or without a snapshot', () => {
  const shown: Wallpaper = { id: 'summer-coast', own: false, strength: 45, tint: 'theme', showAircraft: true };
  const snap = { flight: flight(), stage: { id: 'climb' } } as unknown as Snapshot;
  assert.deepEqual(aircraftFor(shown, snap, false), { code: 'XTWN', phase: 'climb' });
  assert.equal(aircraftFor({ ...shown, own: true }, snap, false), null);
  assert.equal(aircraftFor({ ...shown, showAircraft: false }, snap, false), null);
  assert.equal(aircraftFor(shown, snap, true), null);
  assert.equal(aircraftFor(shown, null, false), null);
  assert.equal(aircraftFor(undefined, snap, false), null);
  assert.equal(aircraftFor(shown, { ...snap, flight: null }, false), null);
});

test('sceneDataUrl is an svg data URL that decodes to the text', () => {
  const url = sceneDataUrl('<svg a="1"/>');
  assert.ok(url.startsWith('data:image/svg+xml;charset=utf-8,'));
  assert.equal(decodeURIComponent(url.slice(url.indexOf(',') + 1)), '<svg a="1"/>');
});
