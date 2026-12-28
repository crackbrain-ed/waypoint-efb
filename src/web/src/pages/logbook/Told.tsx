// What stands on the page of "Did the briefing hold?", under the answer. The two lines of the wind are in the page of the flight, which is read for them.
import { useCallback, useMemo } from 'react';
import { readingWords } from '../../reading.ts';
import { answerIn } from '../../stage/insights/answers.ts';
import { toldWords, weatherDrawn, windDrawn, windTitle } from '../../stage/insights/told.ts';
import type { AnswerOf } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { WayLines } from '../../ui/data/WayLines.tsx';
import type { AnswerProps } from './answerPart.ts';
import { Shown } from './Shown.tsx';
import { useReading } from './useKept.ts';
import { useRead } from './useRead.ts';

export default function Told({ page, view, lost, flightPage, down }: AnswerProps<'told'>) {
  const { newest } = page, { told, failed, again } = useRead(useCallback(() => flightPage(newest), [flightPage, newest]), newest);
  useReading(!told && !failed);
  const wind = useMemo(() => told && windDrawn(told, view), [told, view]), { title, sub, table } = useMemo(() => weatherDrawn(page, answerIn(view, 'told') as AnswerOf<'told'>, view), [page, view]);
  return (
    <>
      <section className="wl-page-insights__section" aria-labelledby="told-wind">
        <h2 className="wl-page-logbook__title" id="told-wind">{windTitle(newest, view)}</h2>
        {failed && (
          <div className="wl-page-logbook__group">
            <Sentence tone="failed" icon="failed" second={failed}>{toldWords.unread}</Sentence>
            <div><Button kind="quiet" press="ins.told.again" disabled={lost} onPress={again}>{toldWords.again}</Button></div>
          </div>
        )}
        {!told && !failed && <Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence>}
        {wind && <><div data-v="ins.told.wind"><WayLines {...wind.lines} /></div><p data-v="ins.told.gave">{wind.says.join(' ')}</p></>}
      </section>
      <section className="wl-page-insights__section" aria-labelledby="told-weather">
        <h2 className="wl-page-logbook__title" id="told-weather">{title}</h2>
        <p className="wl-page-insights__sub" data-v="ins.told.of">{sub}</p>
        {table && <Shown {...table} wire="ins.told" down={down} />}
      </section>
    </>
  );
}
