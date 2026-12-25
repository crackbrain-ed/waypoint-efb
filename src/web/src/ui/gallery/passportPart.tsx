import { Button } from '../base/Button.tsx';
import { Bars, type BarsProps } from '../data/Bars.tsx';
import { Stamps, type Stamp } from '../data/Stamps.tsx';
import { nothing } from './bookParts.tsx';

/** The passport and the rhythm, from data that was worked out once. The tests of the scenes that draw them hold them to the page. */
interface Said { title: string; link: string; says: string | null }
export interface PassportData { passport: Said & { stamps: Stamp[]; empty: string }; rhythm: Said & { bars: BarsProps } }

const Head = ({ title, link, says, id, press }: Said & { id: string; press: string }) => (
  <div className="wl-page-insights__head">
    <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
    <Button kind="link" press={press} onPress={nothing}>{link}</Button>
    {says && <p className="wl-page-insights__sub">{says}</p>}
  </div>
);

export const PassportPart = ({ stamps, empty, ...said }: PassportData['passport']) => (
  <div className="wl-page-logbook__wide">
    <section className="wl-page-insights__section" aria-labelledby="passport">
      <Head {...said} id="passport" press="ins.pass.all" />
      <div data-v="ins.pass"><Stamps stamps={stamps} empty={empty} /></div>
    </section>
  </div>
);

export const RhythmPart = ({ bars, ...said }: PassportData['rhythm']) => (
  <div className="wl-page-logbook__narrow">
    <section className="wl-page-insights__section" aria-labelledby="rhythm">
      <Head {...said} id="rhythm" press="ins.rhythm.evenings" />
      <div data-v="ins.rhythm"><Bars {...bars} /></div>
    </section>
  </div>
);
