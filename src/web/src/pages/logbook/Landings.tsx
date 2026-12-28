// What stands on the four pages of a landing, under the answer: figures, sentences, the drawing with a landing to pick, and two groups side by side.
import { useMemo } from 'react';
import { landingDrawn } from '../../stage/insights/landing.ts';
import { landingWords, type LandingChart, type LandingDrawn } from '../../stage/insights/landings.ts';
import { nightDrawn } from '../../stage/insights/night.ts';
import { runwayDrawn } from '../../stage/insights/runway.ts';
import { windDrawn } from '../../stage/insights/wind.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { chosenAt, type Picked } from '../../ui/data/Chart.tsx';
import { FigureTable } from '../../ui/data/FigureTable.tsx';
import { PointField } from '../../ui/data/PointField.tsx';
import { RunwayView } from '../../ui/data/RunwayView.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { WindRose } from '../../ui/weather/WindRose.tsx';
import type { AnswerProps } from './answerPart.ts';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { withWays } from './Ways.tsx';

function Drawing({ kind, line, pick }: LandingChart & { pick: Picked & { onOpen: (id: string) => void } }) {
  if (kind === 'runway') return <RunwayView {...line} pick={pick} />;
  if (kind === 'field') return <PointField {...line} pick={pick} />;
  const { label, ...more } = line;
  return <TrendLine {...more} label={(shown) => label.replace('#', `${shown}`)} {...pick} />;
}

function Landings({ drawn: { figures, changed, says, rose, title, sub, chart, empty, only, notes, groups }, down }: { drawn: LandingDrawn } & Pick<TabProps, 'down'>) {
  // The drawing chooses the newest first.
  const [picked, pick] = useKept('answer.landing', ''), [blown, blow] = useKept('answer.wind', ''), opens = (flight: string) => down({ tab: 'logbook', flight }), above = rose?.line.landings;
  return (
    <div className="wl-page-insights__landings">
      {(figures.length > 0 || says.length > 0) && (
        <div className="wl-page-insights__section">
          {figures.length > 0 && <ul className="wl-page-insights__figures">{figures.map(({ id, sign, under, ...f }) => <li key={id}><Value wire="ins.landing.figures" {...f} state={sign ? 'sign' : 'ok'} sign={sign} under={under ? { text: under, whole: true } : undefined} /></li>)}</ul>}
          {changed.length > 0 && <p data-v="ins.landing.changed"><b>{landingWords.changed}</b> {changed.join(' ')}</p>}
          {says.map((text) => <p key={text}>{text}</p>)}
        </div>
      )}
      {rose && (
        <section className="wl-page-insights__section" aria-labelledby="winds">
          <h2 className="wl-page-logbook__title" id="winds">{rose.title}</h2>
          {rose.sub && <p className="wl-page-insights__sub">{rose.sub}</p>}
          <div data-v="ins.landing.winds"><WindRose {...rose.line} pick={{ value: blown, press: 'ins.landing.wind', onPick: blow, onOpen: opens, open: { text: landingWords.open, press: 'ins.landing.open' } }} /></div>
        </section>
      )}
      <section className="wl-page-insights__section" aria-labelledby={title ? 'landings' : 'answer'}>
        {title && <h2 className="wl-page-logbook__title" id="landings">{title}</h2>}
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
        <div data-v="ins.landing.drawing">
          {chart ? <Drawing {...chart} pick={{ value: picked, press: 'ins.landing.pick', onPick: pick, onOpen: opens, elsewhere: above?.[chosenAt(above, blown)]?.id, open: { text: landingWords.open, press: 'ins.landing.open' } }} /> : empty && <p className="wl-page-insights__empty">{empty}</p>}
          {only && <><p>{only.said}</p><div><Button kind="link" start press="ins.landing.open" onPress={() => opens(only.id)}>{landingWords.open}</Button></div></>}
        </div>
        {notes.map((text) => <p className="wl-page-insights__sub" key={text}>{text}</p>)}
      </section>
      {groups && (
        <section className="wl-page-insights__section" aria-labelledby="groups">
          <h2 className="wl-page-logbook__title" id="groups">{groups.title}</h2>
          <div data-v="ins.landing.groups"><FigureTable label={groups.title} {...groups.table} rows={withWays(groups.table.rows)} /></div>
          <p className="wl-page-insights__sub">{groups.note}</p>
        </section>
      )}
    </div>
  );
}

export const Landing = ({ page, view, down, choice }: AnswerProps<'landing'>) => <Landings drawn={useMemo(() => landingDrawn(page, view, choice), [page, view, choice])} down={down} />;
export const Runway = ({ page, view, down, choice }: AnswerProps<'runway'>) => <Landings drawn={useMemo(() => runwayDrawn(page, view, choice), [page, view, choice])} down={down} />;
export const Wind = ({ page, view, down }: AnswerProps<'wind'>) => <Landings drawn={useMemo(() => windDrawn(page, view), [page, view])} down={down} />;
export const Night = ({ page, view, down }: AnswerProps<'night'>) => <Landings drawn={useMemo(() => nightDrawn(page, view), [page, view])} down={down} />;
