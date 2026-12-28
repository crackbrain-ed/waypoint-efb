import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights.json';
import { Sentence } from '../../base/Sentence.tsx';
import { AnswersPart, type AnswersData } from '../answersPart.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';

/** Insights with a part that can't be shown, over the part below it. pages/logbook/faultScene.test.ts holds it to the page. */
const { frame } = book as unknown as { frame: BookFrame }, { answers } = data.last as unknown as { answers: AnswersData };

export default () => (
  <BookPage frame={frame} tab="home">
    <div className="wl-page-logbook">
      <div className="wl-page-logbook__all"><div data-v="page.part"><Sentence tone="failed" icon="failed">This part can't be shown.</Sentence></div></div>
      <AnswersPart {...answers} />
    </div>
  </BookPage>
);

export const check = (): string[] => [...checkBook(), ...apart()];
