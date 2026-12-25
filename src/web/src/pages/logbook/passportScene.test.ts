// The gallery's scene of the passport and the rhythm is the page's: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/passportScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openLogbook } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { drawnPassport } from '../../testing/passportScene.ts';
import { passportViews } from '../../testing/passportViews.ts';
import { load } from '../../testing/snapshots.ts';

after(close);

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-passport.json', import.meta.url);
  const now = JSON.parse(JSON.stringify(Object.fromEntries(Object.entries(passportViews).map(([name, view]) => [name, drawnPassport(view())]))));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-passport.tsx');
  const drawn = () => ['passport', 'rhythm'].map((id) => document.querySelector(`[aria-labelledby="${id}"]`)!.parentElement!.outerHTML.split(/(?=<)/));
  for (const [name, view] of Object.entries(passportViews)) {
    const { end } = await openLogbook({ told: load('vatsim-cruise'), insights: view(), history: historyAt() }, 'Insights'), page = drawn();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.deepEqual(drawn(), page, name);
    act(() => root.unmount());
  }
});
