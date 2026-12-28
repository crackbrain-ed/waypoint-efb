// A year as a whole, one press from You: its flights and hours, the air time month by month, what was the most, and the landings of each type.
import { words, yearOf } from '../../stage/insights/year.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Bars } from '../../ui/data/Bars.tsx';
import { Safe } from '../Safe.tsx';
import { Facts } from './Facts.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';
import { ShowWays, Ways } from './Ways.tsx';

export default function Year({ view, sub, up, down }: TabProps) {
  // The codes alone: a dozen names would be a paragraph.
  const year = yearOf(view, sub.key), [picked, pick] = useKept<string | null>('month', null);
  if (!year) return null;
  const { chart, first, touchdown } = year, openFlight = (flight: string) => down({ tab: 'logbook', flight });
  return (
    <>
      <section aria-labelledby="year" data-v="year.top">
        <div><Button kind="link" icon="chevron-left" press="year.back" onPress={up}>{words.back}</Button></div>
        <p className="wl-page-insights-you__quiet">{year.when}</p>
        <h2 className="wl-page-insights-you__top" id="year" tabIndex={-1}><Ways text={year.title} ways={year.ways} /></h2>
        {year.say && <p className="wl-page-insights-you__say">{year.say}</p>}
        {year.notes.map((n) => <p className="wl-page-insights-you__note" key={n}>{n}</p>)}
      </section>
      <section className="wl-page-insights__section" aria-labelledby="year-months">
        <h2 className="wl-page-insights-you__title" id="year-months">{words.byMonth}</h2>
        <div data-v="year.months"><Safe part="year.months"><Bars {...chart} pick={{ value: chart.columns.some((c) => c.id === picked) ? picked! : first, press: 'year.month', onPick: pick, way: (id) => <ShowWays ways={year.shown[id]} /> }} /></Safe></div>
      </section>
      <ul className="wl-page-insights-you__lines wl-page-insights-you__year" id="year-lines" data-v="year.lines">
        <Facts facts={year.rows} onOpen={openFlight} />
        <li>
          <div className="wl-page-insights-you__line">
            <span className="wl-page-insights-you__quiet">{touchdown.name}</span>
            <ul>{touchdown.types.map((t) => <li className="wl-page-insights-you__type" key={t.type}><b>{t.type}</b><b>{t.figure}</b><span className="wl-page-insights-you__quiet">{t.rest}</span></li>)}</ul>
            {touchdown.note && <span className="wl-page-insights-you__quiet wl-page-insights-you__more">{touchdown.note}</span>}
          </div>
        </li>
        <Facts facts={year.last} onOpen={openFlight} />
      </ul>
      <div><Measured {...year.how} link={words.how} /></div>
    </>
  );
}
