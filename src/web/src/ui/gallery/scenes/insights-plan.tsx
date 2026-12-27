import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-plan.json';
import { Button } from '../../base/Button.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { How, nothing, type HowFacts, type HowWords } from '../bookParts.tsx';
import { PlanPart, RoutePart, ToldPart, type PlanData, type PlanWords, type TableData, type ToldData } from '../planParts.tsx';

/** The pages of three questions: how good the plan is, whether the briefing held, and the same route again. pages/logbook/planScene.test.ts holds the data and the drawing to the page. */
interface Drawn { question: string; answer: string; how: HowFacts; plan?: PlanData; told?: ToldData; route?: TableData }
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
const { words, drawn } = data as unknown as { words: PlanWords & Record<'back' | 'how', string>; drawn: Record<string, Drawn> };

/** From their lower end. */
const down: Record<string, string> = { 'plan foot': 'plan', 'told foot': 'told', 'mixed foot': 'told mixed' }, of = (view: string) => down[view] ?? view;
export const views = [...Object.keys(drawn), ...Object.keys(down)];
/** Only the ring moves, and the chart's one line: both keep their still picture themselves. */
export const stillElsewhere = true;
/** Every view is measured at every size. The pictures of the three whole pages are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => !['plan', 'told', 'route'].includes(v)).map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'plan' }: { view?: string }) {
  useLayoutEffect(() => {
    if (!down[view]) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, go = () => { main.scrollTop = main.scrollHeight; }, sizes = new ResizeObserver(go);
    go();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  const { question, answer, how, plan, told, route } = drawn[of(view)];
  return (
    <BookPage frame={frame} tab="home">
      <section className="wl-page-insights__section" aria-labelledby="answer">
        <div><Button kind="link" icon="chevron-left" press="ins.answer.back" onPress={nothing}>{words.back}</Button></div>
        <div data-v="ins.answer">
          <p className="wl-page-logbook__quiet" id="answer-question">{question}</p>
          <h2 className="wl-page-insights__answer" id="answer" aria-describedby="answer-question" tabIndex={-1}>{answer}</h2>
        </div>
      </section>
      {plan && <PlanPart {...plan} words={words} key={view} />}
      {told && <ToldPart {...told} words={words} key={view} />}
      {route && <RoutePart table={route} words={words} key={view} />}
      <div data-v="ins.answer.how"><How {...how} said={{ ...measured, link: words.how }} /></div>
    </BookPage>
  );
}

/** Every flight that can be told has its point, and nothing of a table is cut. */
export function check(view = 'plan'): string[] {
  const wrong = [...checkBook(), ...apart()], { plan } = drawn[of(view)], points = document.querySelectorAll('svg.wl-chart .wl-chart__dot').length, wanted = plan ? plan.spread.rows.reduce((n, r) => n + r.flights.filter(Boolean).length, 0) : 0;
  if (points !== wanted) wrong.push(`${points} points, not ${wanted}`);
  for (const cell of document.querySelectorAll<HTMLElement>('.wl-figure-table__cell')) if (cell.scrollWidth > cell.clientWidth + 1) wrong.push(`"${cell.textContent}" is cut`);
  return wrong;
}
