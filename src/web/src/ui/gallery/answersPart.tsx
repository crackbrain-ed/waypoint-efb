import { AnswerList, type AnswerListProps } from '../data/AnswerList.tsx';
import { nothing } from './bookParts.tsx';
import { PickBox, type ListWords, type Pick } from './choicePart.tsx';

export interface AnswersData { title: string; type?: { pick: Pick; list: ListWords; of: string }; groups: { id: string; title: string; rows: AnswerListProps<string>['rows'] }[] }

/** "Your flights answer" as Insights draws it. */
export const AnswersPart = ({ title, groups, type }: AnswersData) => (
  <div className="wl-page-logbook__all">
    <section className="wl-page-insights__section" aria-labelledby="answers">
      <h2 className="wl-page-logbook__title" id="answers">{title}</h2>
      <div className="wl-page-insights__answers" data-v="ins.answers">
        {groups.map(({ id, title: name, rows }) => (
          <section className="wl-page-insights__asked" data-group={id} aria-labelledby={`answers-${id}`} key={id}>
            <h3 className={type && id === 'flying' ? 'wl-said' : 'wl-page-insights__about'} id={`answers-${id}`}>{name}</h3>
            {type && id === 'flying' && <><PickBox {...type.pick} list={type.list} press="ins.answers.type" /><p className="wl-page-insights__sub" data-v="ins.answers.of" aria-live="polite">{type.of}</p></>}
            <AnswerList rows={rows} press="ins.answers.open" onOpen={nothing} />
          </section>
        ))}
      </div>
    </section>
  </div>
);
