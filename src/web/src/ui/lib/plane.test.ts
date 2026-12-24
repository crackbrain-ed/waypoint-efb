import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import type { Types } from '../../wallpaperAircraft.ts';
import { noseUp, outlinesOf, shapeOf, stand } from './plane.ts';

const dir = new URL('../../../../../design-system/wallpapers/aircraft/', import.meta.url);
const types: Types = JSON.parse(readFileSync(new URL('types.json', dir), 'utf8'));
const read = (file: string) => readFileSync(new URL(file, dir), 'utf8');
const sides = Object.values(types.aircraft).map((a) => a.side.file);

test('the view from above is turned nose up', () => {
  assert.equal(noseUp(0.11866), 'rotate(-90) scale(0.1187)');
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

test('nothing of a file but its outlines and how dense they are', () => {
  const { paths } = outlinesOf('<svg onload="bad()"><script>bad()</script><path onclick="bad()" d="M0 0L9 4Z" opacity=".5"/><g id="gear" display="none"><path d="M1 1L2 8Z"/></g></svg>', false);
  assert.deepEqual(paths, [{ d: 'M0 0L9 4Z', opacity: '.5' }]);
});
