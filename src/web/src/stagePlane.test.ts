import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { stagePlane } from './stagePlane.ts';
import type { Types } from './wallpaperAircraft.ts';

const dir = new URL('../../../design-system/wallpapers/aircraft/', import.meta.url);
const types: Types = JSON.parse(readFileSync(new URL('types.json', dir), 'utf8'));
const read = (file: string) => readFileSync(new URL(file, dir), 'utf8');

test('the drawing: the type, a relative, the general shape of its family, or none for a type nobody knows', () => {
  for (const [code, file] of [['A320', 'a320.svg'], ['b739', 'b738.svg'], ['B734', 'generic-narrowbody.svg'], ['BCS3', 'generic-narrowbody.svg'],
    ['C208', 'generic-turboprop.svg'], ['MD82', 'generic-regional.svg'], ['IL96', 'generic-quad.svg'], ['MD11', 'generic-widebody.svg']]) {
    assert.equal(stagePlane(code, types, 'climb')?.file, file, code);
  }
  for (const code of ['XTWN', 'ZZZZ', '', null]) assert.equal(stagePlane(code, types, 'climb'), null, String(code));
});

test('Sec15: a strange code is only looked up and finds nothing', () => {
  for (const code of ['../a320', '<svg onload=x>', 'constructor', '__proto__', 'toString', '', 'A'.repeat(500)]) assert.equal(stagePlane(code, types, 'climb'), null, code);
  // Also in a table whose names are its own: an inherited name is no type.
  assert.equal(stagePlane('CONSTRUCTOR', { ...types, icao: Object.create({ CONSTRUCTOR: 'a320' }) }), null);
});

test('every code and every family leads to a side view that is there', () => {
  for (const code of Object.keys(types.icao)) assert.ok(existsSync(new URL(stagePlane(code, types, 'climb')!.file, dir)), code);
  for (const [pattern, id] of types.families) assert.ok(existsSync(new URL(types.aircraft[id].side.file, dir)), pattern);
});

test('the length: as given for 40 m, others damped', () => {
  const px = (code: string) => Math.round(stagePlane(code, types, 'climb')!.length);
  assert.deepEqual([px('A320'), px('AT76'), px('A388')], [74, 63, 102]);
  const plane = stagePlane('A320', types, 'climb')!;
  assert.ok(Math.abs(plane.scale * types.aircraft.a320.length * 10 - plane.length) < 1e-9);
});

test('the flight screen: its own length per place, the longest held at the stand', () => {
  const px = (code: string, place: Parameters<typeof stagePlane>[2]) => Math.round(stagePlane(code, types, place)!.length);
  assert.deepEqual([px('A320', 'stand'), px('A320', 'parked'), px('A320', 'climb'), px('A320', 'descent'), px('A320', 'above')], [145, 111, 74, 60, 45]);
  for (const code of Object.keys(types.icao)) {
    assert.ok(stagePlane(code, types, 'stand')!.length <= 160, code);
    const above = stagePlane(code, types, 'above')!;
    assert.ok(existsSync(new URL(above.file, dir)) && above.file.endsWith('-plan.svg'), code);
    assert.ok(!read(above.file).includes('id="gear"'), code);
  }
  assert.equal(px('B77W', 'stand'), 160);
  for (const place of ['stand', 'parked', 'climb', 'descent', 'above', 'ticket', 'ticketNarrow'] as const) assert.equal(stagePlane('ZZZZ', types, place), null, place);
});
