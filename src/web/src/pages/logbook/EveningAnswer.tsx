// What stands on the page of "Where do the minutes before off blocks go?": the first two parts of Evenings.
import { CHANGED } from '../../stage/insights/changed.ts';
import { dotsOf, habitOf, stepsOf, words } from '../../stage/insights/evenings.ts';
import { Value } from '../../ui/base/Value.tsx';
import type { AnswerProps } from './answerPart.ts';
import { Dots, Steps } from './EveningParts.tsx';

export default function EveningAnswer({ page: { account, steps, evenings }, view, down }: AnswerProps<'evening'>) {
  const { title, ...dots } = dotsOf(evenings, view.today), { figures, changed } = habitOf(view);
  return (
    <>
      {figures.length + changed.length > 0 && (
        <div className="wl-page-insights__section" data-v="ev.habit">
          {figures.length > 0 && <ul className="wl-page-insights__figures">{figures.map(({ id, under, ...f }) => <li key={id}><Value wire="ev.habit.figures" {...f} under={under ? { text: under, whole: true } : undefined} /></li>)}</ul>}
          {changed.length > 0 && <p><b>{CHANGED}</b> {changed.join(' ')}</p>}
        </div>
      )}
      <section className="wl-page-insights__section" aria-labelledby="evening">
        <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="evening">{words.last}</h2><p className="wl-page-insights__sub">{words.fact}</p></div>
        <Steps {...stepsOf(account, steps)} />
      </section>
      {evenings.length > 1 && (
        <section className="wl-page-insights__section" aria-labelledby="evening-bars">
          <h2 className="wl-page-logbook__title" id="evening-bars">{title}</h2>
          <Dots {...dots} open={(flight) => down({ tab: 'logbook', flight })} />
        </section>
      )}
    </>
  );
}
