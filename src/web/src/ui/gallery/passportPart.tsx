import { Bars, type BarsProps } from '../data/Bars.tsx';

/** The rhythm, from data that was worked out once. The tests of the scenes that draw it hold it to the page. */
export interface RhythmData { rhythm: { title: string; says: string; bars: BarsProps } }

export const RhythmPart = ({ title, says, bars }: RhythmData['rhythm']) => (
  <div className="wl-page-logbook__narrow">
    <section className="wl-page-insights__section" aria-labelledby="rhythm">
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="rhythm">{title}</h2><p className="wl-page-insights__sub">{says}</p></div>
      <div data-v="ins.rhythm"><Bars {...bars} /></div>
    </section>
  </div>
);
