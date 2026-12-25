// The gallery's scene of the tab Aircraft and of one type is the page's: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/aircraftScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { drawnAircraft } from '../../testing/aircraftScene.ts';
import { aircraftViews } from '../../testing/aircraftViews.ts';
import { openAircraft } from '../../testing/openBook.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';

after(close);

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-aircraft.json', import.meta.url), now = JSON.parse(JSON.stringify(drawnAircraft()));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-aircraft.tsx');
  const plain = (part: Element) => part.outerHTML.replace(/(id="|(labelledby|describedby|controls)=")[^"]*/g, '$1').split(/(?=<)/), parts = () => [...document.querySelectorAll('.wl-page-logbook__part > *')].map(plain);
  for (const [name, view] of Object.entries(aircraftViews)) {
    const { end } = await openAircraft(view()), drawn = parts();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.ok(drawn.length > 0, name);
    assert.deepEqual(parts(), drawn, name);
    act(() => root.unmount());
  }
});
