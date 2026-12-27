import { useState } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-descent.json';
import { Button } from '../../base/Button.tsx';
import { Value, type ValueProps } from '../../base/Value.tsx';
import { TrendLine, type TrendLineProps, type TrendPoint } from '../../data/TrendLine.tsx';
import { AnswerFrame, GoesPart, HabitPart, type FrameData, type FrameWords, type GoesData, type GoesWords, type HabitData } from '../answerParts.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { nothing, type HowWords } from '../bookParts.tsx';

/** Where do I start down, from words that were worked out once. pages/logbook/approachScene.test.ts holds them to the page. In `label` a # stands for the count. */
interface Drawn { frame: FrameData; title: string; points: TrendPoint[]; level: (Omit<ValueProps, 'wire'> & { id: string })[]; goes: GoesData; habit: HabitData | null }
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
const { words, around, goesWords, chart, label, drawn } = data as unknown as {
  words: Record<'open' | 'levelNote', string>; around: FrameWords; goesWords: GoesWords; chart: Omit<TrendLineProps, 'label' | 'points' | 'value' | 'press' | 'onPick'>; label: string; drawn: Record<string, Drawn>;
};

export const views = Object.keys(drawn), stillElsewhere = true;
export const kept = Object.fromEntries(views.filter((v) => v !== 'full').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'full' }: { view?: string }) {
  const { frame: around1, title, points, level, goes, habit } = drawn[view], [picked, pick] = useState<string | null>(null), newest = points.at(-1)!;
  return (
    <BookPage frame={frame} tab="home">
      <AnswerFrame {...around1} words={around} measured={measured}>
        <section className="wl-page-insights__section" aria-labelledby="descent">
          <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="descent">{title}</h2></div>
          <div data-v="ans.down">
            {points.filter((p) => p.value !== null).length > 1
              ? <TrendLine {...chart} label={(shown) => label.replace('#', `${shown}`)} points={points} value={picked ?? newest.id} press="ans.down.pick" onPick={pick} onOpen={nothing} open={{ text: words.open, press: 'ans.down.open' }} />
              : <><p>{newest.said}</p><Button kind="link" beside press="ans.down.open" onPress={nothing}>{words.open}</Button></>}
          </div>
        </section>
        <div className="wl-page-logbook">
          <div className="wl-page-logbook__wide"><GoesPart found={goes} words={goesWords} /></div>
          <div className="wl-page-logbook__narrow">{habit && <HabitPart {...habit} />}</div>
          {level.length > 0 && (
            <div className="wl-page-logbook__all" data-v="ans.level">
              <ul className="wl-page-logbook__facts">{level.map(({ id, ...f }) => <li className="wl-page-logbook__fact" key={id}><Value wire="ans.level.figure" {...f} /></li>)}</ul>
              <p className="wl-page-insights__sub">{words.levelNote}</p>
            </div>
          )}
        </div>
      </AnswerFrame>
    </BookPage>
  );
}

/** Every flight has its point, and no word lies on another. */
export function check(view = 'full'): string[] {
  const wrong = [...checkBook(), ...apart()], { points } = drawn[view], dots = document.querySelectorAll('[data-v="ans.down"] svg.wl-chart .wl-chart__dot:not([data-chosen])').length, wanted = points.length > 1 ? points.length : 0;
  if (dots !== wanted) wrong.push(`${dots} points, not ${wanted}`);
  return wrong;
}
