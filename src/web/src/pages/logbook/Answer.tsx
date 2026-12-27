// The frame of a question's page: the way back, the question, its answer as the title, what the question draws, and how it is measured.
import { useCallback, useEffect } from 'react';
import type { Question } from '../../book.ts';
import { readingWords } from '../../reading.ts';
import { answerIn, hasPage, opened, pageOf, questionOf, withAnswer, words } from '../../stage/insights/answers.ts';
import { tabNames } from '../../stage/logbook.ts';
import type { Answer as Told, AnswerPages } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { missing } from '../around/NoPage.tsx';
import { answerParts, type AnyAnswer } from './answerPart.ts';
import { Measured } from './Measured.tsx';
import { markedFor, type TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { usePart } from './usePart.ts';
import { useRead } from './useRead.ts';
import { Ways } from './Ways.tsx';

function Content({ entry, page, answered, props }: { entry: AnyAnswer; page: AnswerPages[Question]; answered: boolean; props: TabProps }) {
  const { Part, why } = usePart(entry), without = why && missing(why);
  return Part ? <Part {...props} page={page} answered={answered} /> : without && <div className="wl-page-logbook__group">{without.sentence}<div>{without.press}</div></div>;
}

export default function Answer(props: TabProps) {
  const { view, sub, lost, up, from, change, answerPage, seen } = props, id = sub.q!;
  const { told, failed, again } = useRead(useCallback(() => answerPage(id), [answerPage, id]), `${view.logbook[0]?.id} ${answerIn(view, id)?.state} ${view.waiting}`);
  // One opening is told once, also when the pilot comes back up to it.
  const [sent, setSent] = useKept('answer.seen', false);
  useReading(!told && !failed);
  useEffect(() => {
    if (!told) return;
    const put = withAnswer(told.answer as Told);
    change(put);
    // A flight that has ended meanwhile can take the answer away: its row says so, and the page goes.
    if (!hasPage({ ...view, ...put(view) }, id)) return up();
    if (sent || told.answer.state !== 'answered') return;
    setSent(true);
    seen(id).then(() => change(opened(id)), () => {});
  }, [told]);
  const { question, title, ways, how } = pageOf(id, view), entry = answerParts.find((e) => e.id === id);
  return (
    <>
      <section className="wl-page-insights__section" aria-labelledby="answer">
        <div><Button kind="link" icon="chevron-left" press="ins.answer.back" onPress={up}>{from.q ? questionOf(from.q) : tabNames[markedFor(from.tab) as keyof typeof tabNames]}</Button></div>
        <div data-v="ins.answer">
          <p className="wl-page-logbook__quiet" id="answer-question">{question}</p>
          <h2 className="wl-page-insights__answer" id="answer" aria-describedby="answer-question" tabIndex={-1}><Ways text={title} ways={ways} /></h2>
        </div>
      </section>
      {failed && (
        <div className="wl-page-logbook__group">
          <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>
          <div><Button kind={told ? 'quiet' : 'filled'} press="ins.answer.again" disabled={lost} onPress={again}>{words.again}</Button></div>
        </div>
      )}
      {!told && !failed && <Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence>}
      {told && entry && (told.page || entry.always) && <Content entry={entry} page={told.page as AnswerPages[Question]} answered={told.answer.state === 'answered'} props={props} />}
      <div data-v="ins.answer.how"><Measured {...how} link={words.how} /></div>
    </>
  );
}
