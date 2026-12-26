// The gallery's scene of the tab Evenings is the page's: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/eveningsScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { drawnEvenings, said } from '../../testing/eveningsScene.ts';
import { eveningsViews } from '../../testing/eveningsViews.ts';
import { openEvenings } from '../../testing/openBook.ts';

after(close);

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-evenings.json', import.meta.url);
  const now = JSON.parse(JSON.stringify({ ...said, drawn: Object.fromEntries(Object.entries(eveningsViews).map(([name, view]) => [name, drawnEvenings(view())])) }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-evenings.tsx');
  const plain = (part: Element) => part.outerHTML.replace(/(id="|(labelledby|describedby|controls)=")[^"]*/g, '$1').split(/(?=<)/), parts = () => [...document.querySelectorAll('.wl-page-logbook__part > *')].map(plain);
  for (const [name, view] of Object.entries(eveningsViews)) {
    const { end } = await openEvenings(view()), drawn = parts();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.ok(drawn.length > 0, name);
    assert.deepEqual(parts(), drawn, name);
    act(() => root.unmount());
  }
});
