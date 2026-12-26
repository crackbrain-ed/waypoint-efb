// The gallery's scene of Approach in depth is the page: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/approachScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { approachViews, type ApproachCase } from '../../testing/approachViews.ts';
import { openApproaches } from '../../testing/openBook.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';

after(close);
const { chart, gatesOf, headOf, howApproach, howGates, inDepth, noneSay, words, written } = await source('/src/stage/insights/approach.ts') as typeof import('../../stage/insights/approach.ts');
const { readingWords } = await source('/src/reading.ts') as typeof import('../../reading.ts');

function drawnOf({ insights, approaches }: ApproachCase) {
  const flown = approaches === 'reading' || 'refused' in approaches ? null : approaches, depth = flown && inDepth(flown, insights.today);
  return {
    ...headOf(flown), how: howApproach(insights), ...(approaches === 'reading' && { reading: readingWords('approaches') }), ...(approaches !== 'reading' && 'refused' in approaches && { unread: approaches.refused }),
    ...(flown && !depth && { none: noneSay(flown.leftOut) }), ...(depth && { depth, gates: { ...gatesOf(insights), how: howGates(insights) } }),
  };
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-approach.json', import.meta.url), { text, short } = written.step(0), many = (s: string) => s.replace('0', '#');
  const now = JSON.parse(JSON.stringify({ words, chart, step: { text: many(text), short: many(short) }, drawn: Object.fromEntries(Object.entries(approachViews).map(([name, view]) => [name, drawnOf(view())])) }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-approach.tsx');
  // The marks of the parts that open are the page's own count.
  const drawn = () => document.querySelector('.wl-page-logbook__part')!.outerHTML.replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/);
  for (const [name, view] of Object.entries(approachViews)) {
    const { end } = await openApproaches(view()), shown = drawn();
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
