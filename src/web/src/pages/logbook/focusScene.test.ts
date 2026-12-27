// The gallery's scene of "For the next flight" and of the page of the goals is the page's: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/focusScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { drawnFocus, drawnGoal } from '../../testing/focusScene.ts';
import { focusViews, goalViews, newer, REFUSED } from '../../testing/focusViews.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
const press = (of: string) => act(() => document.querySelector<HTMLElement>(of)!.click());

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-focus.json', import.meta.url);
  const all = [...Object.entries(focusViews).map(([name, view]) => [name, drawnFocus(view())]), ...Object.entries(goalViews).map(([name, one]) => [name, drawnGoal(one)])], now = JSON.parse(JSON.stringify(Object.fromEntries(all)));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-focus.tsx');
  const plain = (e: Element) => e.outerHTML.replace(/(id="|(labelledby|describedby|controls)="|for=")[^"]*/g, '$1').split(/(?=<)/);
  for (const name of Object.keys(now)) {
    const one = goalViews[name], first = (one?.view ?? focusViews[name as keyof typeof focusViews])(), parts = () => (one ? [...document.querySelectorAll('.wl-page-logbook__part > :not([data-v="log.waiting"])')] : [document.querySelector('[aria-labelledby="focus"]')!]).map(plain);
    let reads = 0;
    const { sent, end } = await openLogbook({ told: load('vatsim-cruise'), insights: first, history: historyAt() }, 'Insights', { insights: async () => structuredClone(reads++ && one?.stale ? { ...first, coaching: newer(first) } : first) });
    if (one) {
      press('[data-press="ins.focus.change"]');
      for (const until = Date.now() + 20_000; Date.now() < until && !document.querySelector('#goal');) await settle();
      if (one.first) press(`[data-press="ins.goals.first"][value="${one.first}"]`);
      if (one.stale) press('[data-press="ins.goals.save"]');
      if (one.stale) await sent.at(-1)!.answer({ error: { code: 'coaching-changed', message: REFUSED } }, 409);
      await settle();
    }
    const drawn = parts();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.equal(drawn.length, one ? 2 : 1, name);
    assert.deepEqual(parts(), drawn, name);
    act(() => root.unmount());
  }
});
