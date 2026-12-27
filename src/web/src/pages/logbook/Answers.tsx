// "Your flights answer" on Insights: twelve questions with their answers. One that is answered opens its page.
import { groupsOf, words } from '../../stage/insights/answers.ts';
import { AnswerList } from '../../ui/data/AnswerList.tsx';
import type { TabProps } from './tab.ts';

export default function Answers({ view, down }: TabProps) {
  return (
    <section className="wl-page-insights__section" aria-labelledby="answers">
      <h2 className="wl-page-logbook__title" id="answers">{words.title}</h2>
      <div className="wl-page-insights__answers" data-v="ins.answers">
        {groupsOf(view).map(({ id, title, rows }) => (
          <section className="wl-page-insights__asked" data-group={id} aria-labelledby={`answers-${id}`} key={id}>
            <h3 className="wl-page-insights__about" id={`answers-${id}`}>{title}</h3>
            <AnswerList rows={rows} press="ins.answers.open" onOpen={(q) => down({ tab: 'home', q })} />
          </section>
        ))}
      </div>
    </section>
  );
}
