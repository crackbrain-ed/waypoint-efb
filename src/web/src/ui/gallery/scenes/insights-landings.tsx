import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-landings.json';
import { Button } from '../../base/Button.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { How, nothing, type HowFacts, type HowWords } from '../bookParts.tsx';
import { LandingsPart, type LandingsData, type LandingsWords } from '../landingsPart.tsx';

/** The four pages of a landing: how it touches down, where on the runway, with the wind across and at night. pages/logbook/landingsScene.test.ts holds the data and the drawing to the page. */
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
const { words, drawn } = data as unknown as { words: LandingsWords & Record<'back' | 'how', string>; drawn: Record<string, LandingsData & { question: string; answer: string; how: HowFacts }> };

/** From their lower end. */
const down: Record<string, string> = { 'touchdown foot': 'touchdown', 'wind foot': 'wind', 'night foot': 'night' }, of = (view: string) => down[view] ?? view;
export const views = [...Object.keys(drawn), ...Object.keys(down)];
/** The long line has drawn itself: TrendLine keeps its still picture. */
export const stillElsewhere = true;
/** Every view is measured at every size. The pictures of the four whole pages are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => !['touchdown', 'runway', 'wind', 'night'].includes(v)).map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'touchdown' }: { view?: string }) {
  useLayoutEffect(() => {
    if (!down[view]) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, go = () => { main.scrollTop = main.scrollHeight; }, sizes = new ResizeObserver(go);
    go();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  const { question, answer, how, ...shown } = drawn[of(view)];
  return (
    <BookPage frame={frame} tab="home">
      <section className="wl-page-insights__section" aria-labelledby="answer">
        <div><Button kind="link" icon="chevron-left" press="ins.answer.back" onPress={nothing}>{words.back}</Button></div>
        <div data-v="ins.answer">
          <p className="wl-page-logbook__quiet" id="answer-question">{question}</p>
          <h2 className="wl-page-insights__answer" id="answer" aria-describedby="answer-question" tabIndex={-1}>{answer}</h2>
        </div>
      </section>
      <LandingsPart {...shown} words={words} key={view} />
      <div data-v="ins.answer.how"><How {...how} said={{ ...measured, link: words.how }} /></div>
    </BookPage>
  );
}

/** Each figure is whole, and every landing is drawn once. */
export function check(view = 'touchdown'): string[] {
  const wrong = [...checkBook(), ...apart()], { chart, figures, rose } = drawn[of(view)], count = (what: string) => document.querySelectorAll(what).length;
  if (count('.wl-value') !== figures.length) wrong.push(`${count('.wl-value')} figures`);
  for (const cut of document.querySelectorAll<HTMLElement>('.wl-value__name, .wl-value__word, .wl-value__unit, .wl-value__sign')) if (cut.scrollWidth > cut.clientWidth + 1 && getComputedStyle(cut).overflow === 'hidden') wrong.push(`"${cut.textContent}" is cut`);
  if (chart?.kind === 'field' && count('svg.wl-chart g > .wl-chart__dot, svg.wl-chart g > .wl-point-field__ground') !== chart.line.points.length + (rose?.line.landings.length ?? 0) + count('svg.wl-chart .wl-point-field__ground')) wrong.push('a landing is not drawn');
  return wrong;
}
