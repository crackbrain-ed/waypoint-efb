import { Button } from '../base/Button.tsx';
import { Bars, type BarsProps } from '../data/Bars.tsx';
import { nothing } from './bookParts.tsx';

/** The rhythm, from data that was worked out once. The tests of the scenes that draw it hold it to the page. */
interface Said { title: string; link: string; says: string | null }
export interface RhythmData { rhythm: Said & { bars: BarsProps } }

const Head = ({ title, link, says, id, press }: Said & { id: string; press: string }) => (
  <div className="wl-page-insights__head">
    <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
    <Button kind="link" press={press} onPress={nothing}>{link}</Button>
    {says && <p className="wl-page-insights__sub">{says}</p>}
  </div>
);

export const RhythmPart = ({ bars, ...said }: RhythmData['rhythm']) => (
  <div className="wl-page-logbook__narrow">
    <section className="wl-page-insights__section" aria-labelledby="rhythm">
      <Head {...said} id="rhythm" press="ins.rhythm.evenings" />
      <div data-v="ins.rhythm"><Bars {...bars} /></div>
    </section>
  </div>
);
