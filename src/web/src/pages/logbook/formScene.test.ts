// The gallery's scene of the form, the focus and what is next is the page's: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/formScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source, type Page } from '../../testing/dom.ts';
import { formViews, newer } from '../../testing/formViews.ts';
import { type } from '../../testing/flows.ts';
import { openLogbook } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { load } from '../../testing/snapshots.ts';
import { drawnForm } from '../../testing/formScene.ts';
import type { Insights } from '../../state.ts';

after(close);
const { bandFault, bandsSay, choiceOf, draftOf, firstOptions, hasBand, NO_SECOND, nowSay, secondOptions, withFirst, words } = await source('/src/stage/insights/focus.ts') as typeof import('../../stage/insights/focus.ts');
const { chart, last20, words: words20 } = await source('/src/stage/insights/last20.ts') as typeof import('../../stage/insights/last20.ts');
const REFUSED = 'Your goals have changed since this page showed them. Nothing was saved: check them and try again.';
const press = (page: Page, id: string) => act(() => document.querySelector<HTMLElement>(`[data-press="${id}"]`)!.click());

/** The sheet as a pilot brings it there. */
const sheets: Record<string, { view: () => Insights; first?: 'rate'; to?: string; stale?: true }> = {
  sheet: { view: formViews.full }, 'sheet with a band': { view: formViews['less good'], to: '90' }, 'sheet refused': { view: formViews.full, first: 'rate', stale: true },
};
function sheetOf({ view, first, to, stale }: (typeof sheets)[string]) {
  const { coaching } = view(), begun = draftOf(coaching), draft = { ...(first ? withFirst(begun, first) : begun), ...(to && { to }) };
  return {
    words, first: choiceOf(draft.first), second: draft.second ? choiceOf(draft.second) : { id: NO_SECOND, text: words.noSecond }, firsts: firstOptions(coaching), seconds: secondOptions(coaching, draft),
    ...(hasBand(draft) && { band: { from: draft.from, to: draft.to, say: bandsSay(coaching), fault: to ? bandFault(draft, coaching) : null } }), ...(stale && { said: { why: REFUSED, now: nowSay(newer(view())) } }),
  };
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-form.json', import.meta.url), { label, ...line } = chart;
  const now = JSON.parse(JSON.stringify({
    ...Object.fromEntries(Object.entries(formViews).map(([name, view]) => [name, drawnForm(view())])),
    beside: { ...drawnForm(formViews.full()), last20: { words: words20, chart: line, label: label(0).replace('last 0', 'last #'), ...last20(formViews.full())! } },
    // After the refusal the goals behind the sheet are the newer ones.
    ...Object.fromEntries(Object.entries(sheets).map(([name, one]) => [name, { ...drawnForm(one.stale ? { ...one.view(), coaching: newer(one.view()) } : one.view()), sheet: sheetOf(one) }])),
  }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-form.tsx');
  const plain = (e: Element) => e.outerHTML.replace(/ value="[^"]*"/g, '').replace(/(id="|(labelledby|describedby|controls)="|for=")[^"]*/g, '$1').split(/(?=<)/).map((t) => (t.startsWith('<input') ? t.split(/ (?=[\w-]+="|[\w-]+>?$)/).map((a) => a.replace('>', '')).sort().join(' ') : t));
  const parts = () => [...document.querySelectorAll('[aria-labelledby="form"], [aria-labelledby="focus"], [aria-labelledby="next"], .wl-popover')].map(plain), typed = () => [...document.querySelectorAll<HTMLInputElement>('.wl-popover input')].map((i) => i.value);
  for (const name of Object.keys(now)) {
    const one = sheets[name], first = one ? one.view() : (formViews[name as keyof typeof formViews] ?? formViews.full)();
    let reads = 0;
    const { page, sent, end } = await openLogbook({ told: load('vatsim-cruise'), insights: first, history: historyAt() }, 'Insights', { insights: async () => structuredClone(reads++ && one?.stale ? { ...first, coaching: newer(first) } : first) });
    if (one) {
      press(page, 'ins.focus.change');
      if (one.first) { press(page, 'ins.goals.first'); act(() => [...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) => o.textContent!.trim() === 'Landing rate in a band')!.click()); }
      if (one.to) { type(document.querySelector<HTMLInputElement>('[data-press="ins.goals.to"]')!, one.to); }
      if (one.to || one.stale) press(page, 'ins.goals.save');
      if (one.stale) await sent.at(-1)!.answer({ error: { code: 'coaching-changed', message: REFUSED } }, 409);
    }
    const drawn = parts(), fields = typed();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    if (one && !document.querySelector('.wl-popover')) press(page, 'ins.focus.change');
    assert.equal(drawn.length, one ? 4 : 3, name);
    assert.deepEqual(parts(), drawn, name);
    assert.deepEqual(typed(), fields, name);
    act(() => root.unmount());
  }
});
