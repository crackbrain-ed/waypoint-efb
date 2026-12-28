// Evenings: the last evening in its steps and its pieces, the last 20 from Dispatch to off blocks, what the checks caught, and the rhythm.
import type { ReactNode } from 'react';
import { eveningsOf, lineWords, words } from '../../stage/insights/evenings.ts';
import { leftOut, words as log } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Tag } from '../../ui/base/Tag.tsx';
import { EveningLine } from '../../ui/data/EveningLine.tsx';
import type { HowMeasuredProps } from '../../ui/data/HowMeasured.tsx';
import { Dots, Steps } from './EveningParts.tsx';
import { Safe } from '../Safe.tsx';
import { Measured } from './Measured.tsx';
import { Rhythm } from './Rhythm.tsx';
import type { TabProps } from './tab.ts';

function Section({ id, title, place, how, subs, children }: { id: string; title: string; place: 'all' | 'wide' | 'narrow'; how: Pick<HowMeasuredProps, 'title' | 'measure'>; subs: readonly string[]; children?: ReactNode }) {
  return (
    <section className={`wl-page-logbook__${place} wl-page-insights__section`} aria-labelledby={id}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
        <Measured {...how} />
        {subs.map((text) => <p className="wl-page-insights__sub" key={text}>{text}</p>)}
      </div>
      <Safe part={`logbook.${id}`}>{children}</Safe>
    </section>
  );
}

export default function Evenings({ view, start, down }: TabProps) {
  const tab = eveningsOf(view), left = leftOut(view), unread = left && <p data-v="log.left">{left}</p>;
  if (!tab) return <>{unread}<div className="wl-page-logbook__group" data-v="log.empty"><Sentence>{log.first}</Sentence><Button press="log.start" onPress={start}>{log.none}</Button></div></>;
  const { top, last, bars, caught } = tab;
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all" aria-labelledby="evenings" data-v="ev.top">
          {top.quiet && <p className="wl-page-logbook__quiet">{top.quiet}</p>}
          <h2 className="wl-page-insights-evenings__title" id="evenings">{top.title}</h2>
          {top.say && <p className="wl-page-insights-evenings__say">{top.say}</p>}
        </section>
        <Section id="evening" title={words.last} place="all" how={last.how} subs={last.says}>
          {last.steps && <Steps {...last.steps} />}
          {last.line && (({ said, ...line }) => <div data-v="ev.last"><p>{said}</p><EveningLine {...lineWords} {...line} empty={words.none} /></div>)(last.line)}
        </Section>
        <Section id="evening-bars" title={bars.title} place="all" how={bars.how} subs={bars.says}>
          {bars.chart && <Dots {...bars.chart} open={(flight) => down({ tab: 'logbook', flight })} />}
        </Section>
        <Section id="caught" title={words.caught} place="wide" how={caught.how} subs={[caught.sub]}>
          <ul data-v="ev.caught">
            {caught.items.map((item, i) => (
              <li className="wl-page-insights-evenings__catch" key={i}>
                <span><b className="wl-page-insights-evenings__what">{item.title}</b>{item.detail && <span className="wl-page-insights-evenings__detail">{item.detail}</span>}</span>
                <span className="wl-page-insights-evenings__when">{item.when}</span>
                <Tag tone="muted">{item.badge}</Tag>
              </li>
            ))}
          </ul>
        </Section>
        <Safe part="logbook.rhythm" on={view}><Rhythm view={view} /></Safe>
      </div>
    </>
  );
}
