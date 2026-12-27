// What stands on the four pages of a landing, under the answer: figures, sentences, the drawing with a landing to pick, and two groups side by side.
import { useMemo } from 'react';
import { landingDrawn } from '../../stage/insights/landing.ts';
import { landingWords, type LandingChart, type LandingDrawn } from '../../stage/insights/landings.ts';
import { nightDrawn } from '../../stage/insights/night.ts';
import { runwayDrawn } from '../../stage/insights/runway.ts';
import { windDrawn } from '../../stage/insights/wind.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import type { Picked } from '../../ui/data/Chart.tsx';
import { FigureTable } from '../../ui/data/FigureTable.tsx';
import { PointField } from '../../ui/data/PointField.tsx';
import { RunwayView } from '../../ui/data/RunwayView.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import type { AnswerProps } from './answerPart.ts';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { useLeft } from './useLeft.ts';

function Drawing({ kind, line, pick }: LandingChart & { pick: Picked & { onOpen: (id: string) => void } }) {
  if (kind === 'runway') return <RunwayView {...line} pick={pick} />;
  if (kind === 'field') return <PointField {...line} pick={pick} />;
  const { label, ...more } = line;
  return <TrendLine {...more} label={(shown) => label.replace('#', `${shown}`)} {...pick} />;
}

function Landings({ drawn: { figures, changed, says, title, sub, chart, empty, only, notes, groups }, open }: { drawn: LandingDrawn } & Pick<TabProps, 'open'>) {
  // The drawing chooses the newest first.
  const [picked, pick] = useKept('answer.landing', ''), { page, opens } = useLeft(open, 'ins.landing.open', 'ins.landing.pick', 'answer.left');
  return (
    <div className="wl-page-insights__landings" ref={page}>
      {(figures.length > 0 || says.length > 0) && (
        <div className="wl-page-insights__section">
          {figures.length > 0 && <ul className="wl-page-insights__figures">{figures.map(({ id, sign, under, ...f }) => <li key={id}><Value wire="ins.landing.figures" {...f} state={sign ? 'sign' : 'ok'} sign={sign} under={under ? { text: under, whole: true } : undefined} /></li>)}</ul>}
          {changed.length > 0 && <p data-v="ins.landing.changed"><b>{landingWords.changed}</b> {changed.join(' ')}</p>}
          {says.map((text) => <p key={text}>{text}</p>)}
        </div>
      )}
      <section className="wl-page-insights__section" aria-labelledby={title ? 'landings' : 'answer'}>
        {title && <h2 className="wl-page-logbook__title" id="landings">{title}</h2>}
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
        <div data-v="ins.landing.drawing">
          {chart ? <Drawing {...chart} pick={{ value: picked, press: 'ins.landing.pick', onPick: pick, onOpen: opens, open: { text: landingWords.open, press: 'ins.landing.open' } }} /> : empty && <p className="wl-page-insights__empty">{empty}</p>}
          {only && <><p>{only.said}</p><div><Button kind="link" start press="ins.landing.open" onPress={() => opens(only.id)}>{landingWords.open}</Button></div></>}
        </div>
        {notes.map((text) => <p className="wl-page-insights__sub" key={text}>{text}</p>)}
      </section>
      {groups && (
        <section className="wl-page-insights__section" aria-labelledby="groups">
          <h2 className="wl-page-logbook__title" id="groups">{groups.title}</h2>
          <div data-v="ins.landing.groups"><FigureTable label={groups.title} {...groups.table} /></div>
          <p className="wl-page-insights__sub">{groups.note}</p>
        </section>
      )}
    </div>
  );
}

export const Landing = ({ page, view, open }: AnswerProps<'landing'>) => <Landings drawn={useMemo(() => landingDrawn(page, view), [page, view])} open={open} />;
export const Runway = ({ page, view, open }: AnswerProps<'runway'>) => <Landings drawn={useMemo(() => runwayDrawn(page, view), [page, view])} open={open} />;
export const Wind = ({ page, view, open }: AnswerProps<'wind'>) => <Landings drawn={useMemo(() => windDrawn(page, view), [page, view])} open={open} />;
export const Night = ({ page, view, open }: AnswerProps<'night'>) => <Landings drawn={useMemo(() => nightDrawn(page, view), [page, view])} open={open} />;
