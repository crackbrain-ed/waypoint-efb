// "Your flights answer" on Insights: twelve questions with their answers. One that is answered opens its page. With more than one type its rows are those of
// the type that is chosen over them.
import { useCallback, useEffect, useMemo } from 'react';
import { groupsOf, words } from '../../stage/insights/answers.ts';
import { isOfType, standsSay, typeSay, typesOf, words as choice } from '../../stage/insights/choice.ts';
import type { AnswersView } from '../../state.ts';
import { AnswerList } from '../../ui/data/AnswerList.tsx';
import { Failed, TypePick } from './AnswerChoices.tsx';
import type { TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { useRead } from './useRead.ts';

/** `answers` null: the core knows no such type. */
interface Read { of: string; answers: AnswersView | null }

export default function Answers({ view, sub, lost, down, beside, answers }: TabProps) {
  const first = view.answers.type, chosen = sub.type ?? first, other = chosen !== null && chosen !== first;
  const read = useCallback((): Promise<Read | null> => {
    if (!other) return Promise.resolve(null);
    if (!chosen) return Promise.resolve({ of: chosen, answers: null });
    return answers(chosen).then((got) => ({ of: chosen, answers: got }), (e: Error & { status?: number }) => {
      if (e.status === 400) return { of: chosen, answers: null };
      throw e;
    });
  }, [answers, chosen, other]);
  const { told, failed, again } = useRead(read, `${view.logbook[0]?.id} ${view.waiting}`), [kept, keep] = useKept<Read | null>('answers.type', null);
  useEffect(() => { if (told?.answers) keep(told); }, [told]);
  // Until the answers of a choice are there those before it stay, and say of which type they are.
  const last = told ?? kept, own = other && last?.answers ? last.answers : view.answers, unknown = other && told?.of === chosen && !told.answers;
  useReading(other && !told && !failed && kept?.of !== chosen);
  const shown = useMemo(() => ({ ...view, answers: own }), [view, own]), now = own.type === chosen ? 'told' : failed || unknown ? 'unread' : 'reading', many = typesOf(view).length > 0;
  return (
    <section className="wl-page-insights__section" aria-labelledby="answers">
      <h2 className="wl-page-logbook__title" id="answers">{words.title}</h2>
      <div className="wl-page-insights__answers" data-v="ins.answers">
        {groupsOf(shown).map(({ id, title, rows }) => (
          <section className="wl-page-insights__asked" data-group={id} aria-labelledby={`answers-${id}`} key={id}>
            <h3 className={many && id === 'flying' ? 'wl-said' : 'wl-page-insights__about'} id={`answers-${id}`}>{title}</h3>
            {many && id === 'flying' && (
              <>
                <div className="wl-page-insights-answer__type"><TypePick view={view} chosen={chosen} label={choice.flying} press="ins.answers.type" onPick={(type) => beside({ tab: 'home', type })} /></div>
                {own.type !== null && !unknown && <p className="wl-page-insights__sub" data-v="ins.answers.of" aria-live="polite">{standsSay(typeSay(view, own.type), now)}</p>}
              </>
            )}
            {id === 'flying' && unknown && <p data-v="ins.answers.of">{choice.cantType}</p>}
            {id === 'flying' && other && failed && <Failed failed={failed} lost={lost} again={again} quiet />}
            <AnswerList rows={rows} press="ins.answers.open" onOpen={(q) => down({ tab: 'home', q, ...(isOfType(q) && own.type !== null && own.type !== first && { type: own.type }) })} />
          </section>
        ))}
      </div>
    </section>
  );
}
