// The gallery's scene of the last 20 flights is the page's section: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/last20Scene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { last20Views } from '../../testing/last20Views.ts';
import { openLogbook } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
const { chart, last20, words } = await source('/src/stage/insights/last20.ts') as typeof import('../../stage/insights/last20.ts');

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-last20.json', import.meta.url), { label, ...rest } = chart;
  const now = JSON.parse(JSON.stringify({ words: { ...words, many: words.title(0).replace('0', '#'), one: words.title(1) }, chart: rest, label: label(0).replace('last 0', 'last #'), drawn: Object.fromEntries(Object.entries(last20Views).map(([name, view]) => [name, last20(view())])) }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-last20.tsx');
  const drawn = () => document.querySelector('[aria-labelledby="last-20"]')!.parentElement!.outerHTML.split(/(?=<)/);
  for (const [name, view] of Object.entries(last20Views)) {
    const { end } = await openLogbook({ told: load('vatsim-cruise'), insights: view(), history: historyAt() }, 'Insights'), page = drawn();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.deepEqual(drawn(), page, name);
    act(() => root.unmount());
  }
});
