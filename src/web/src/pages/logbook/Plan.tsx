// What stands on the page of "How good is the plan?", under the answer.
import { useMemo } from 'react';
import { planDrawn, planWords } from '../../stage/insights/plan.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { PlanSpread } from '../../ui/data/PlanSpread.tsx';
import type { AnswerProps } from './answerPart.ts';

export default function Plan({ page, view, down, choice }: AnswerProps<'plan'>) {
  const { title, spread, note, says, tens, open } = useMemo(() => planDrawn(page, view, choice?.range === 'all'), [page, view, choice]);
  return (
    <>
      <section className="wl-page-insights__section" aria-labelledby="plan">
        <h2 className="wl-page-logbook__title" id="plan">{title}</h2>
        <div data-v="ins.plan.spread"><PlanSpread {...spread} ids={page.flights.map((f) => f.id)} /></div>
        {note && <p className="wl-page-insights__sub" data-v="ins.plan.left">{note}</p>}
        <div><Button kind="link" start press="ins.plan.open" onPress={() => down({ tab: 'logbook', flight: open.id })}>{open.text}</Button></div>
      </section>
      <section className="wl-page-insights__section" aria-labelledby="plan-air">
        <h2 className="wl-page-logbook__title" id="plan-air">{planWords.air}</h2>
        <p data-v="ins.plan.air">{says.join(' ')}</p>
        {tens && <Value wire="ins.plan.tens" {...tens} state="ok" under={{ text: tens.under, whole: true }} />}
      </section>
    </>
  );
}
