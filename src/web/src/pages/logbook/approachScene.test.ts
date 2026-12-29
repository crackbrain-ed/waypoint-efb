// The gallery's scenes of the approach and of the start of descent are the pages: their data are the pages' words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/approachScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { FormRow, Insights, Pair } from '../../state.ts';
import { approachViews, descentViews, type ApproachCase, type DescentCase } from '../../testing/approachViews.ts';
import { drawnChoice, list } from '../../testing/choiceScene.ts';
import { openApproaches, openDescent } from '../../testing/openBook.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';

after(close);
const { chart, gatesOf, headOf, howApproach, howGates, inDepth, noneSay, outOf, wideOf, words, written } = await source('/src/stage/insights/approach.ts') as typeof import('../../stage/insights/approach.ts');
const down = await source('/src/stage/insights/descent.ts') as typeof import('../../stage/insights/descent.ts');
const { goesWith, words: goesWords } = await source('/src/stage/insights/goesWith.ts') as typeof import('../../stage/insights/goesWith.ts');
const { habitOf } = await source('/src/stage/insights/form.ts') as typeof import('../../stage/insights/form.ts');
const { isAnswered, pageOf, words: { how } } = await source('/src/stage/insights/answers.ts') as typeof import('../../stage/insights/answers.ts');
const { readingWords } = await source('/src/reading.ts') as typeof import('../../reading.ts');
const { unreadSay } = await source('/src/phrases.ts') as typeof import('../../phrases.ts');

const frameOf = (view: Insights, id: 'stable' | 'descent') => ({ frame: pageOf(id, view) }), besideOf = (view: Insights, id: 'approach' | 'descent', pair: Pair, form: FormRow) => ({ goes: goesWith(pair), habit: habitOf(view, id, form) });
function approachOf({ insights, page, approaches, asked = undefined }: ApproachCase) {
  const wide = wideOf(asked ?? null), flown = approaches === 'reading' || 'refused' in approaches ? null : approaches, depth = flown && inDepth(flown, insights.today), told = isAnswered(insights, 'stable') ? page : null;
  return {
    frame: { ...pageOf('stable', insights, asked?.range === 'all'), ...(asked && drawnChoice('stable', asked, insights)) }, ...headOf(flown), how: howApproach(insights), ...(approaches === 'reading' && { reading: readingWords('approaches') }), ...(approaches !== 'reading' && 'refused' in approaches && { unread: unreadSay(words.unread, approaches.refused) }),
    ...(flown && !depth && { none: noneSay(flown.leftOut) }), ...(depth && { depth }), ...(told && { told: { out: outOf(told, insights), ...besideOf(insights, 'approach', told.descent, told.form) } }), ...(page && { gates: { ...gatesOf(page, insights, wide?.range === 'all'), how: howGates(insights) } }),
  };
}
const descentOf = ({ insights, page }: DescentCase) => ({ ...frameOf(insights, 'descent'), ...besideOf(insights, 'descent', page.stable, page.form), ...down.descentOf(page, insights) });

const { text, short } = written.step(0), many = (s: string) => s.replace('0', '#'), around = { back: 'Insights', how, list };
const drawnAs = <T>(views: Record<string, () => T>, one: (view: T) => object) => Object.fromEntries(Object.entries(views).map(([name, view]) => [name, one(view())]));
const scenes = {
  'scenes/insights-approach.json': { data: { words, around, goesWords, chart, step: { text: many(text), short: many(short) }, drawn: drawnAs(approachViews, approachOf) }, open: Object.entries(approachViews).map(([name, view]) => [name, () => openApproaches(view())] as const) },
  'scenes/insights-descent.json': { data: { words: { open: down.words.open, levelNote: down.words.levelNote }, around, goesWords, chart: down.chart, label: many(down.labelOf(0)), drawn: drawnAs(descentViews, descentOf) }, open: Object.entries(descentViews).map(([name, view]) => [name, () => openDescent(view())] as const) },
};
for (const [path, { data, open }] of Object.entries(scenes)) test(`${path} has the data of the page, and draws what the page draws`, async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL(`../../../../../design-system/line/${path}`, import.meta.url), now = JSON.parse(JSON.stringify(data));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source(`/src/ui/gallery/${path.replace('.json', '.tsx')}`);
  // The marks of the parts that open are the page's own count.
  const drawn = () => document.querySelector('.wl-page-logbook__part')!.outerHTML.replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/);
  for (const [name, opened] of open) {
    const { end } = await opened(), shown = drawn();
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
