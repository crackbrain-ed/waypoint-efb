import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-answer.json';
import { Button } from '../../base/Button.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { ChoicesPart, SplitPart, type ChoicesData, type ListWords, type SplitData } from '../choicePart.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { How, nothing, Numbers, type HowFacts, type HowWords, type Way } from '../bookParts.tsx';

/** The frame of a question's page, from words that were worked out once. pages/logbook/answerScene.test.ts holds them to the page. What a question draws in it has scenes of its own. */
interface Drawn { question: string; title: string; ways?: Way[]; how: HowFacts; reading?: string; unread?: string; cant?: string; choices?: ChoicesData; split?: SplitData }
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords };
const { words, drawn } = data as unknown as { words: Record<'back' | 'unread' | 'again' | 'how' | 'plain', string> & { list: ListWords }; drawn: Record<string, Drawn> };

export const views = Object.keys(drawn);
/** Only the ring moves, and it keeps its still picture itself. */
export const stillElsewhere = true;
export const kept = Object.fromEntries(views.filter((v) => v !== 'answer' && v !== 'split').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'answer' }: { view?: string }) {
  const { question, title, ways, how, reading, unread, cant, choices, split } = drawn[view];
  return (
    <BookPage frame={frame} tab="home">
      <section className="wl-page-insights__section" aria-labelledby="answer">
        <div><Button kind="link" icon="chevron-left" press="ins.answer.back" onPress={nothing}>{words.back}</Button></div>
        <div data-v="ins.answer">
          <p className="wl-page-logbook__quiet" id="answer-question">{question}</p>
          <h2 className="wl-page-insights__answer" id="answer" aria-describedby="answer-question" tabIndex={-1}><Numbers text={title} ways={ways} /></h2>
          {cant && <p>{cant}</p>}
        </div>
        {cant && <div><Button kind="quiet" press="ins.answer.plain" onPress={nothing}>{words.plain}</Button></div>}
        {choices && <ChoicesPart {...choices} list={words.list} />}
      </section>
      {unread && <div className="wl-page-logbook__group"><Sentence tone="failed" icon="failed" second={unread}>{words.unread}</Sentence><div><Button press="ins.answer.again" onPress={nothing}>{words.again}</Button></div></div>}
      {reading && <Sentence tone="working" icon="logbook">{reading}</Sentence>}
      {split && <SplitPart {...split} list={words.list} />}
      {!cant && <div data-v="ins.answer.how"><How {...how} said={{ ...measured, link: words.how }} /></div>}
    </BookPage>
  );
}
export const check = (): string[] => [...checkBook(), ...apart()];
