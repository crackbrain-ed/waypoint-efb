// The gallery's scene of the form is the page's: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/formScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { formViews } from '../../testing/formViews.ts';
import { openLogbook } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load } from '../../testing/snapshots.ts';
import { drawnForm } from '../../testing/formScene.ts';

after(close);
const { chart, last20, words: words20 } = await source('/src/stage/insights/last20.ts') as typeof import('../../stage/insights/last20.ts');

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-form.json', import.meta.url), { label, ...line } = chart;
  const now = JSON.parse(JSON.stringify({
    ...Object.fromEntries(Object.entries(formViews).map(([name, view]) => [name, drawnForm(view())])),
    beside: { ...drawnForm(formViews.full()), last20: { words: { ...words20, many: words20.title(0).replace('0', '#'), one: words20.title(1) }, chart: line, label: label(0).replace('last 0', 'last #'), ...last20(formViews.full())! } },
  }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-form.tsx');
  const plain = (e: Element) => e.outerHTML.replace(/(id="|(labelledby|describedby|controls)="|for=")[^"]*/g, '$1').split(/(?=<)/);
  const parts = () => [...document.querySelectorAll('[aria-labelledby="form"]')].map(plain);
  for (const name of Object.keys(now)) {
    const { end } = await openLogbook({ told: load('vatsim-cruise'), insights: (formViews[name as keyof typeof formViews] ?? formViews.full)(), history: historyAt() }, 'Insights'), drawn = parts();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.equal(drawn.length, 1, name);
    assert.deepEqual(parts(), drawn, name);
    act(() => root.unmount());
  }
});
