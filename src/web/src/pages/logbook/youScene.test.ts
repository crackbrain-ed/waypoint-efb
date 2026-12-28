// The gallery's scene of the tab You and of a year is the page's: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/youScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load } from '../../testing/snapshots.ts';
import { drawnYear, drawnYou } from '../../testing/youScene.ts';
import { yearViews, youViews } from '../../testing/youViews.ts';

after(close);

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-you.json', import.meta.url);
  const now = JSON.parse(JSON.stringify(Object.fromEntries([...Object.entries(youViews).map(([name, view]) => [name, drawnYou(view())]), ...Object.entries(yearViews).map(([name, view]) => [name, drawnYear(view())])])));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-you.tsx');
  const plain = (part: Element) => part.outerHTML.replace(/(id="|(labelledby|describedby|controls)=")[^"]*/g, '$1').split(/(?=<)/);
  const parts = () => [...document.querySelectorAll('.wl-page-logbook__part > *')].map(plain);
  for (const [name, view] of Object.entries({ ...youViews, ...yearViews })) {
    const { page, end } = await openLogbook({ told: load('vatsim-cruise'), insights: view(), history: historyAt() }, 'You');
    if (name in yearViews) page.click(page.find('[data-press="you.year"]'));
    for (const until = Date.now() + 20_000; name in yearViews && Date.now() < until && !page.all('#year').length;) await settle();
    const drawn = parts();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.ok(drawn.length > 0, name);
    assert.deepEqual(parts(), drawn, name);
    act(() => root.unmount());
  }
});
