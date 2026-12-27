import { useLayoutEffect } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-evening.json';
import { Button } from '../../base/Button.tsx';
import { Value } from '../../base/Value.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { How, nothing, type HowFacts, type HowWords } from '../bookParts.tsx';
import { AtcPart, DotsPart, StepsPart, type AtcData, type AtcWords, type DotsData, type EveningWords, type StepsData } from '../eveningParts.tsx';

/** The pages of two questions: where the minutes before off blocks go, and how much of the way had ATC online. pages/logbook/eveningScene.test.ts holds the data and the drawing to the page. */
interface Drawn { question: string; answer: string; how: HowFacts; evening?: { habit: { figures: { id: string; label: string; figure: string; unit: string; under: string }[]; changed: string[] }; steps: StepsData; title: string; chart?: DotsData }; atc?: AtcData }
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
const { words, drawn } = data as unknown as { words: EveningWords & AtcWords & Record<"back" | "how" | "last" | "fact" | "changed", string>; drawn: Record<string, Drawn> };

/** From their lower end. */
const down: Record<string, true> = { 'evening foot': true, 'atc foot': true }, of = (view: string) => view.replace(/ foot$/, '');
export const views = [...Object.keys(drawn), ...Object.keys(down)], stillAlike = true;
/** Every view is measured at every size. The pictures of the two whole pages are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => !['evening', 'atc'].includes(v)).map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'evening' }: { view?: string }) {
  useLayoutEffect(() => {
    if (!down[view]) return;
    // The pictures are taken in one page of many sizes, and a chart takes its height a moment later.
    const main = document.querySelector('main')!, go = () => { main.scrollTop = main.scrollHeight; }, sizes = new ResizeObserver(go);
    go();
    for (const part of [main, ...main.children]) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  const { question, answer, how, evening, atc } = drawn[of(view)];
  return (
    <BookPage frame={frame} tab="home">
      <section className="wl-page-insights__section" aria-labelledby="answer">
        <div><Button kind="link" icon="chevron-left" press="ins.answer.back" onPress={nothing}>{words.back}</Button></div>
        <div data-v="ins.answer">
          <p className="wl-page-logbook__quiet" id="answer-question">{question}</p>
          <h2 className="wl-page-insights__answer" id="answer" aria-describedby="answer-question" tabIndex={-1}>{answer}</h2>
        </div>
      </section>
      {evening && evening.habit.figures.length + evening.habit.changed.length > 0 && (
        <div className="wl-page-insights__section" data-v="ev.habit">
          {evening.habit.figures.length > 0 && <ul className="wl-page-insights__figures">{evening.habit.figures.map(({ id, under, ...f }) => <li key={id}><Value wire="ev.habit.figures" {...f} under={under ? { text: under, whole: true } : undefined} /></li>)}</ul>}
          {evening.habit.changed.length > 0 && <p><b>{words.changed}</b> {evening.habit.changed.join(' ')}</p>}
        </div>
      )}
      {evening && <section className="wl-page-insights__section" aria-labelledby="evening"><div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="evening">{words.last}</h2><p className="wl-page-insights__sub">{words.fact}</p></div><StepsPart {...evening.steps} words={words} key={view} /></section>}
      {evening?.chart && <section className="wl-page-insights__section" aria-labelledby="evening-bars"><h2 className="wl-page-logbook__title" id="evening-bars">{evening.title}</h2><DotsPart {...evening.chart} words={words} key={view} /></section>}
      {atc && <AtcPart {...atc} words={words} key={view} />}
      <div data-v="ins.answer.how"><How {...how} said={{ ...measured, link: words.how }} /></div>
    </BookPage>
  );
}

/** Every step has its row, every evening its point and every flight its line. */
export function check(view = 'evening'): string[] {
  const wrong = [...checkBook(), ...apart()], { evening, atc } = drawn[of(view)], count = (what: string, wanted = 0) => { const n = document.querySelectorAll(what).length; if (n !== wanted) wrong.push(`${n} of ${what}, not ${wanted}`); };
  count('.wl-value', evening?.habit.figures.length);
  count('.wl-evening-steps__row', evening?.steps.rows.length);
  count('svg.wl-chart .wl-chart__dot', evening?.chart?.points.length);
  count('svg.wl-chart [data-lane]', atc?.lanes.length);
  count('.wl-figure-table__row', atc?.last.rows.length);
  return wrong;
}
