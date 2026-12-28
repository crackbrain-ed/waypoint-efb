// The gallery's scene of a question's page is the page: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/answerScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { answerCases } from '../../testing/answerCases.ts';
import { drawnChoice, list } from '../../testing/choiceScene.ts';
import { openAnswer } from '../../testing/answerPages.ts';
import { givenTo, type AnswerCase } from '../../testing/answerViews.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';

after(close);
const { pageOf, questionOf, viewWith, words: { unread, again, how } } = await source('/src/stage/insights/answers.ts') as typeof import('../../stage/insights/answers.ts');
const { readingWords } = await source('/src/reading.ts') as typeof import('../../reading.ts');
const { words: choice } = await source('/src/stage/insights/choice.ts') as typeof import('../../stage/insights/choice.ts');
/** With what is chosen, and the groups. */
function answeredOf(one: AnswerCase) {
  const { insights, id, asked } = one, own = asked ? viewWith(insights, givenTo(one).answer as Parameters<typeof viewWith>[1], asked.type) : insights;
  return { ...pageOf(id, own, asked?.range === 'all'), ...(asked && drawnChoice(id, asked, own)) };
}
const drawnOf = (one: AnswerCase, { page, id } = one) => (page === 'unknown' ? { question: questionOf(id), title: choice.cant, cant: choice.cantWhy } : { ...answeredOf(one), ...(page === 'reading' && { reading: readingWords('logbook') }), ...(typeof page === 'object' && { unread: page.refused }) });

test('the scene has the data of the page, and draws what the page draws', async () => {
  const file = new URL('../../../../../design-system/line/scenes/insights-answer.json', import.meta.url);
  const now = JSON.parse(JSON.stringify({ words: { back: 'Insights', unread, again, how, plain: choice.plain, list }, drawn: Object.fromEntries(Object.entries(answerCases).map(([name, make]) => [name, drawnOf(make())])) }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-answer.tsx');
  const drawn = () => document.querySelector('.wl-page-logbook__part')!.outerHTML.replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/);
  for (const [name, make] of Object.entries(answerCases)) {
    const { end } = await openAnswer(make()), shown = drawn();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.deepEqual(drawn(), shown, name);
    act(() => root.unmount());
  }
});
