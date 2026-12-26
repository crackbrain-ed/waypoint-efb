// The gallery's scene of the tab Airports and of one airport is the page's: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/airportsScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { drawnAirports } from '../../testing/airportsScene.ts';
import { airportsViews } from '../../testing/airportsViews.ts';
import { openAirports } from '../../testing/openBook.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';

after(close);

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-airports.json', import.meta.url), now = JSON.parse(JSON.stringify(drawnAirports()));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-airports.tsx');
  const drawn = () => document.querySelector('.wl-page-logbook__part')!.outerHTML.replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/);
  for (const [name, view] of Object.entries(airportsViews)) {
    const { end } = await openAirports(view()), shown = drawn();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    // The first of what differs, not all of it: a drawing is long.
    const here = drawn(), at = here.findIndex((part, i) => part !== shown[i]);
    assert.deepEqual([here.length, here[at]], [shown.length, shown[at]], name);
    act(() => root.unmount());
  }
});
