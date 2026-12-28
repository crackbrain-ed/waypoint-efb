import { useState } from 'react';
import { Button } from '../base/Button.tsx';
import { Value } from '../base/Value.tsx';
import { chosenAt, type Picked } from '../data/Chart.tsx';
import { FigureTable, type FigureTableProps } from '../data/FigureTable.tsx';
import { PointField, type PointFieldProps } from '../data/PointField.tsx';
import { RunwayView, type RunwayViewProps } from '../data/RunwayView.tsx';
import { TrendLine, type TrendLineProps } from '../data/TrendLine.tsx';
import { WindRose, type WindRoseProps } from '../weather/WindRose.tsx';
import { nothing, withNumbers } from './bookParts.tsx';

/** What stands on the four pages of a landing, from data that was worked out once. pages/logbook/landingsScene.test.ts holds them to the page. */
type Trend = Omit<TrendLineProps, 'label' | 'value' | 'press' | 'onPick' | 'onOpen' | 'open'> & { label: string };
export interface LandingsData {
  figures: { id: string; label: string; figure?: string; unit?: string; sign?: string; under?: string }[];
  changed: string[]; says: string[]; rose: { title: string; sub: string | null; line: Omit<WindRoseProps, 'pick'> } | null; title: string | null; sub: string | null;
  chart: null | { kind: 'trend'; line: Trend } | { kind: 'runway'; line: Omit<RunwayViewProps, 'pick'> } | { kind: 'field'; line: Omit<PointFieldProps, 'pick'> };
  empty: string | null; only: { id: string; said: string } | null; notes: string[];
  groups: { title: string; table: Pick<FigureTableProps, 'head' | 'rows' | 'least'>; note: string } | null;
}
export type LandingsWords = Record<'changed' | 'open', string>;

function Drawing({ kind, line, pick }: NonNullable<LandingsData['chart']> & { pick: Picked & { onOpen: (id: string) => void } }) {
  if (kind === 'runway') return <RunwayView {...line} pick={pick} />;
  if (kind === 'field') return <PointField {...line} pick={pick} />;
  const { label, ...more } = line;
  return <TrendLine {...more} label={(shown) => label.replace('#', `${shown}`)} {...pick} />;
}

export function LandingsPart({ figures, changed, says, rose, title, sub, chart, empty, only, notes, groups, words }: LandingsData & { words: LandingsWords }) {
  const [picked, pick] = useState(''), [blown, blow] = useState(''), above = rose?.line.landings;
  return (
    <div className="wl-page-insights__landings">
      {(figures.length > 0 || says.length > 0) && (
        <div className="wl-page-insights__section">
          {figures.length > 0 && <ul className="wl-page-insights__figures">{figures.map(({ id, sign, under, ...f }) => <li key={id}><Value wire="ins.landing.figures" {...f} state={sign ? 'sign' : 'ok'} sign={sign} under={under ? { text: under, whole: true } : undefined} /></li>)}</ul>}
          {changed.length > 0 && <p data-v="ins.landing.changed"><b>{words.changed}</b> {changed.join(' ')}</p>}
          {says.map((text) => <p key={text}>{text}</p>)}
        </div>
      )}
      {rose && (
        <section className="wl-page-insights__section" aria-labelledby="winds">
          <h2 className="wl-page-logbook__title" id="winds">{rose.title}</h2>
          {rose.sub && <p className="wl-page-insights__sub">{rose.sub}</p>}
          <div data-v="ins.landing.winds"><WindRose {...rose.line} pick={{ value: blown, press: 'ins.landing.wind', onPick: blow, onOpen: nothing, open: { text: words.open, press: 'ins.landing.open' } }} /></div>
        </section>
      )}
      <section className="wl-page-insights__section" aria-labelledby={title ? 'landings' : 'answer'}>
        {title && <h2 className="wl-page-logbook__title" id="landings">{title}</h2>}
        {sub && <p className="wl-page-insights__sub">{sub}</p>}
        <div data-v="ins.landing.drawing">
          {chart ? <Drawing {...chart} pick={{ value: picked, press: 'ins.landing.pick', onPick: pick, onOpen: nothing, elsewhere: above?.[chosenAt(above, blown)]?.id, open: { text: words.open, press: 'ins.landing.open' } }} /> : empty && <p className="wl-page-insights__empty">{empty}</p>}
          {only && <><p>{only.said}</p><div><Button kind="link" start press="ins.landing.open" onPress={nothing}>{words.open}</Button></div></>}
        </div>
        {notes.map((text) => <p className="wl-page-insights__sub" key={text}>{text}</p>)}
      </section>
      {groups && (
        <section className="wl-page-insights__section" aria-labelledby="groups">
          <h2 className="wl-page-logbook__title" id="groups">{groups.title}</h2>
          <div data-v="ins.landing.groups"><FigureTable label={groups.title} {...groups.table} rows={withNumbers(groups.table.rows)} /></div>
          <p className="wl-page-insights__sub">{groups.note}</p>
        </section>
      )}
    </div>
  );
}
