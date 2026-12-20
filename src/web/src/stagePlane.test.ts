import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { gearDown, noseUp, pitchFor, shapeOf, stagePlane, stand } from './stagePlane.ts';
import type { StageId } from './state.ts';
import type { Types } from './wallpaperAircraft.ts';

const dir = new URL('../../../design-system/wallpapers/aircraft/', import.meta.url);
const types: Types = JSON.parse(readFileSync(new URL('types.json', dir), 'utf8'));
const read = (file: string) => readFileSync(new URL(file, dir), 'utf8');
const sides = Object.values(types.aircraft).map((a) => a.side.file);

test('the drawing: the type, a relative, the general shape of its family, or none for a type nobody knows', () => {
  for (const [code, file] of [['A320', 'a320.svg'], ['b739', 'b738.svg'], ['B734', 'generic-narrowbody.svg'], ['BCS3', 'generic-narrowbody.svg'],
    ['C208', 'generic-turboprop.svg'], ['MD82', 'generic-regional.svg'], ['IL96', 'generic-quad.svg'], ['MD11', 'generic-widebody.svg']]) {
    assert.equal(stagePlane(code, types)?.file, file, code);
  }
  for (const code of ['XTWN', 'ZZZZ', '', null]) assert.equal(stagePlane(code, types), null, String(code));
});

test('Sec15: a strange code is only looked up and finds nothing', () => {
  for (const code of ['../a320', '<svg onload=x>', 'constructor', '__proto__', 'toString', '', 'A'.repeat(500)]) assert.equal(stagePlane(code, types), null, code);
  // Also in a table whose names are its own: an inherited name is no type.
  assert.equal(stagePlane('CONSTRUCTOR', { ...types, icao: Object.create({ CONSTRUCTOR: 'a320' }) }), null);
});

test('every code and every family leads to a side view that is there', () => {
  for (const code of Object.keys(types.icao)) assert.ok(existsSync(new URL(stagePlane(code, types)!.file, dir)), code);
  for (const [pattern, id] of types.families) assert.ok(existsSync(new URL(types.aircraft[id].side.file, dir)), pattern);
});

test('the length: 34 px for 40 m, others damped', () => {
  const px = (code: string) => Math.round(stagePlane(code, types)!.length);
  assert.deepEqual([px('A320'), px('AT76'), px('A388')], [33, 28, 46]);
  const plane = stagePlane('A320', types)!;
  assert.ok(Math.abs(plane.scale * types.aircraft.a320.length * 10 - plane.length) < 1e-9);
});

test('the flight screen: its own length per place, the longest held at the stand, and the view from above turned nose up', () => {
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
  assert.equal(noseUp(0.11866), 'rotate(-90) scale(0.1187)');
});

test('pitch and gear: fixed per stage, level with its wheels out on the ground', () => {
  const table: [StageId | null, number, boolean][] = [['prepare', 0, false], ['taxiOut', 0, false], ['climb', 8, false], ['cruise', 0, false],
    ['descent', -3, false], ['approach', 0, true], ['taxiIn', 0, false], ['onStand', 0, false], [null, 0, false]];
  for (const [stage, pitch, gear] of table) {
    assert.equal(pitchFor(stage, false), pitch, String(stage));
    assert.equal(gearDown(stage, false), gear, String(stage));
    assert.equal(pitchFor(stage, true), 0, `${stage} on the ground`);
    assert.equal(gearDown(stage, true), true, `${stage} on the ground`);
  }
});

test('P6: the lowest point of every drawing stands on the ground line with its wheels on it; the bottom of its box is not that point', () => {
  for (const { length, side: { file } } of Object.values(types.aircraft)) {
    const drawing = read(file);
    const out = shapeOf(drawing, true);
    const gear = [...drawing.match(/<g id="gear"[\s\S]*?<\/g>/)![0].matchAll(/[ML]\S+ ([-\d.]+)/g)].map((m) => Number(m[1]));
    const scale = (34 * Math.sqrt(length / 40)) / (length * 10);
    const above = (out.lowest - Math.max(...gear)) * scale;
    assert.ok(above >= 0 && above < 0.6, `${file}: wheels ${above} px above the line`);
    const [, top, , height] = drawing.match(/viewBox="([^"]+)"/)![1].split(' ').map(Number);
    assert.notEqual(Math.round(out.lowest * 10), Math.round((top + height) * 10), file);
    // On the ground line, whatever the drawing; in the air its origin on the flown line.
    const down = Number(stand(scale, out.lowest, 0, true).match(/translate\(0 ([-\d.]+)\)/)![1]);
    assert.ok(Math.abs(down + out.lowest * scale) < 0.001, file);
    assert.match(stand(scale, out.lowest, 8, false), /^translate\(0 0\) rotate\(-8\) scale/);
  }
});

test('the gear is in the shape only when it is out, and no id comes with it', () => {
  for (const file of sides) {
    const drawing = read(file);
    const paths = (text: string) => text.split('<path').length - 1;
    const out = shapeOf(drawing, true).markup;
    const up = shapeOf(drawing, false).markup;
    assert.equal(paths(out), paths(drawing), file);
    assert.ok(paths(up) === paths(drawing) - 1 && paths(up) > 0, file);
    assert.doesNotMatch(out + up, /\bid=|display=|<\/?svg/, file);
  }
});
