import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { Types } from '../wallpaperAircraft.ts';
import { act, close, createElement as h, createRoot, document, source } from '../testing/dom.ts';

after(close);
const { roomOf } = await source('/src/wallpaperAircraft.ts') as typeof import('../wallpaperAircraft.ts'), { useAircraftDrawing } = await source('/src/pages/aircraftDrawing.ts') as typeof import('./aircraftDrawing.ts');

async function drawingOf(type: string | null, load?: (file: string) => Promise<string>) {
  const seen: (string | null | undefined)[] = [], place = document.createElement('div'), root = createRoot(place);
  const Probe = () => { seen.push(useAircraftDrawing(type, load)); return null; };
  await act(async () => { root.render(h(Probe)); });
  await act(async () => { await new Promise((ok) => setTimeout(ok, 0)); });
  act(() => root.unmount());
  return seen.at(-1);
}

test('the line has the drawing of the type, and the general one of the set for a type nobody knows', async () => {
  const asked: string[] = [], load = async (file: string) => { asked.push(file); return `drawing of ${file}`; };
  for (const [type, file] of [['A320', 'a320.svg'], ['B77W', 'b77w.svg'], ['AT76', 'at76.svg'], ['XTWN', 'generic-narrowbody.svg'], [null, 'generic-narrowbody.svg'], ['../a320', 'generic-narrowbody.svg'], ['__proto__', 'generic-narrowbody.svg']] as const) {
    assert.equal(await drawingOf(type, load), `drawing of ${file}`, String(type));
  }
  assert.deepEqual(asked, ['a320.svg', 'b77w.svg', 'at76.svg', 'generic-narrowbody.svg'], 'each file is read once');
});

test('the room kept for a drawing makes its aircraft as long as the drawing does, to half a pixel', async () => {
  const { planeLength } = await source('/src/ui/line/geometry.ts') as typeof import('../ui/line/geometry.ts'), { unitsOf } = await source('/src/ui/line/Aircraft.tsx') as typeof import('../ui/line/Aircraft.tsx');
  const folder = new URL('../../../../design-system/wallpapers/aircraft/', import.meta.url), { icao, aircraft } = JSON.parse(readFileSync(new URL('types.json', folder), 'utf8')) as Types;
  for (const [code, id] of Object.entries(icao)) {
    const own = unitsOf(readFileSync(new URL(aircraft[id].side.file, folder), 'utf8')), long = (units: number) => planeLength({ width: 1392 }, units);
    assert.ok(own > 0 && Math.abs(long(unitsOf(roomOf(aircraft[id], true))) - long(own)) < 0.5, code);
  }
});

test('a file that does not come leaves the line its own plain plane', async () => {
  assert.equal(await drawingOf('E190', async () => { throw new Error('not there'); }), null);
});

test('no picture of a page in the gallery has the plain plane', () => {
  for (const file of ['stagePage.tsx', 'line.tsx', 'scenes/resume.tsx']) assert.doesNotMatch(readFileSync(new URL(`../ui/gallery/${file}`, import.meta.url), 'utf8'), /drawing=\{null\}/, file);
});
