// The frame of a question's page: the way back, the question, its answer as the title, what is chosen, what the question draws, its flights in groups, and
// how it is measured. A choice changes the page in its place; what stands is drawn by what it was asked for, never by what is chosen meanwhile.
import { useCallback, useEffect, useLayoutEffect, useMemo, useRef } from 'react';
import type { Question } from '../../book.ts';
import { readingWords } from '../../reading.ts';
import { answerIn, hasPage, opened, pageOf, questionOf, viewWith, withAnswer, words } from '../../stage/insights/answers.ts';
import { askOf, hasChoice, isOfRow, isOfType, isWhole, words as choice } from '../../stage/insights/choice.ts';
import { tabNames } from '../../stage/logbook.ts';
import type { Answer as Told, AnswerAsk, AnswerPageOf, AnswerPages, Asked } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { missing } from '../around/NoPage.tsx';
import { Safe } from '../Safe.tsx';
import { answerParts, type AnyAnswer } from './answerPart.ts';
import { AnswerSplit, Choices, Failed, type Now } from './AnswerChoices.tsx';
import { Measured } from './Measured.tsx';
import { markedFor, type TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { usePart } from './usePart.ts';
import { useRead } from './useRead.ts';
import { Ways } from './Ways.tsx';

/** `got` null: the core knows no such choice. */
interface Read { ask: AnswerAsk; got: AnswerPageOf<Question> | null }

function Content({ entry, page, answered, choice, props }: { entry: AnyAnswer; page: AnswerPages[Question]; answered: boolean; choice: Asked | null; props: TabProps }) {
  const { Part, why } = usePart(entry), without = why && missing(why);
  return Part ? <Safe part={`answer.${entry.id}`} on={page}><Part {...props} page={page} answered={answered} choice={choice} /></Safe> : without && <div className="wl-page-logbook__group">{without.sentence}<div>{without.press}</div></div>;
}

export default function Answer(props: TabProps) {
  const { view, sub, lost, up, from, change, beside, answerPage, seen } = props, id = sub.q!, chosen = hasChoice(sub);
  const key = JSON.stringify(askOf(id, sub)), ask = useMemo(() => JSON.parse(key) as AnswerAsk, [key]), whole = isWhole(sub);
  const read = useCallback((): Promise<Read> => (whole ? answerPage(id, ask).then((got) => ({ ask, got }), (e: Error & { status?: number }) => {
    if (e.status === 400 && chosen) return { ask, got: null };
    throw e;
  }) : Promise.resolve({ ask, got: null })), [answerPage, id, ask, whole, chosen]);
  const { told, failed, again } = useRead(read, `${view.logbook[0]?.id} ${answerIn(view, id)?.state} ${view.waiting}`);
  // One opening is told once for each type, also when the pilot comes back up to it.
  const [sent, setSent] = useKept('answer.seen', '');
  useReading(!told && !failed);
  useEffect(() => {
    if (!told?.got) return;
    const answer = told.got.answer as Told, type = isOfType(id) ? answer.type : null, mark = `|${type ?? ''}|`;
    if (isOfRow(sub, view)) {
      const put = withAnswer(answer);
      change(put);
      // A flight that has ended meanwhile can take the answer away: its row says so, and the page goes.
      if (!chosen && !hasPage({ ...view, ...put(view) }, id)) return up();
    }
    if (answer.state !== 'answered' || sent.includes(mark)) return;
    setSent(sent + mark);
    seen(id, type ?? undefined).then(() => { if (type === null || type === view.answers.type) change(opened(id)); }, () => {});
  }, [told]);
  // Its press is gone with the choice that was left out.
  const plain = useRef(false);
  useLayoutEffect(() => { if (plain.current) document.getElementById('answer')?.focus(); plain.current = false; }, [key]);
  const got = told?.got ?? null, asked = got?.asked ?? null, own = useMemo(() => (got ? viewWith(view, got.answer as Told, got.asked?.type) : view), [view, got]);
  const back = <div><Button kind="link" icon="chevron-left" press="ins.answer.back" onPress={up}>{from.q ? questionOf(from.q) : tabNames[markedFor(from.tab) as keyof typeof tabNames]}</Button></div>;
  if (told && !got && told.ask === ask) {
    return (
      <section className="wl-page-insights__section" aria-labelledby="answer">
        {back}
        <div data-v="ins.answer"><p className="wl-page-logbook__quiet" id="answer-question">{questionOf(id)}</p><h2 className="wl-page-insights__answer" id="answer" aria-describedby="answer-question" tabIndex={-1}>{choice.cant}</h2><p>{choice.cantWhy}</p></div>
        <div><Button kind="quiet" press="ins.answer.plain" onPress={() => { plain.current = true; beside({ tab: 'home', q: id }); }}>{choice.plain}</Button></div>
      </section>
    );
  }
  // The answer of the row is of other flights than a choice in the address.
  const known = got !== null || isOfRow(sub, view), { question, title, ways, how } = pageOf(id, own, asked?.range === 'all'), entry = answerParts.find((e) => e.id === id);
  const sameFlights = !!told && told.ask.type === ask.type && told.ask.range === ask.range, late: Now = failed ? 'unread' : 'reading', now = told?.ask === ask ? 'told' : late;
  const pick = (next: { type?: string; range?: string; split?: string }) => beside({ tab: 'home', q: id, type: sub.type, range: sub.range, split: sub.split, ...next });
  return (
    <>
      <section className="wl-page-insights__section" aria-labelledby="answer">
        {back}
        <div data-v="ins.answer">
          <p className="wl-page-logbook__quiet" id="answer-question">{question}</p>
          <h2 className="wl-page-insights__answer" id="answer" aria-describedby="answer-question" tabIndex={-1}>{known ? <Ways text={title} ways={ways} /> : choice.waits}</h2>
        </div>
        {got && <Choices id={id} view={view} sub={sub} type={got.answer.type} asked={asked} now={sameFlights ? 'told' : late} onPick={pick} />}
      </section>
      {failed && !(got && sameFlights && now !== 'told') && (
        <Failed failed={failed} lost={lost} again={again} quiet={!!got} />
      )}
      {!got && !failed && <Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence>}
      {got && entry && (got.page || entry.always) && <Content entry={entry} page={got.page as AnswerPages[Question]} answered={got.answer.state === 'answered'} choice={asked} props={{ ...props, view: own }} key={got.answer.type} />}
      {got && asked && <Safe part="answer.groups" on={asked}><AnswerSplit id={id} view={own} sub={sub} asked={asked} now={now} failed={sameFlights && now !== 'told' ? failed : null} lost={lost} again={again} onPick={pick} /></Safe>}
      <div data-v="ins.answer.how"><Measured {...how} link={words.how} /></div>
    </>
  );
}
