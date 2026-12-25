// Evenings: how long it takes from Dispatch to pushback, the last evening in its pieces, the last 20, and what the checks caught.
import type { ReactNode } from 'react';
import { barWords, eveningsOf, lineWords, words } from '../../stage/insights/evenings.ts';
import { leftOut, words as log } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { Tag } from '../../ui/base/Tag.tsx';
import { Bars } from '../../ui/data/Bars.tsx';
import { EveningLine } from '../../ui/data/EveningLine.tsx';
import type { HowMeasuredProps } from '../../ui/data/HowMeasured.tsx';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';

function Section({ id, title, place, how, subs, children }: { id: string; title: string; place: 'all' | 'wide' | 'narrow'; how: Pick<HowMeasuredProps, 'title' | 'measure'>; subs: readonly string[]; children?: ReactNode }) {
  return (
    <section className={`wl-page-logbook__${place} wl-page-insights__section`} aria-labelledby={id}>
      <div className="wl-page-insights__head">
        <h2 className="wl-page-logbook__title" id={id}>{title}</h2>
        <Measured {...how} />
        {subs.map((text) => <p className="wl-page-insights__sub" key={text}>{text}</p>)}
      </div>
      {children}
    </section>
  );
}

export default function Evenings({ view, start }: TabProps) {
  const tab = eveningsOf(view), left = leftOut(view), unread = left && <p data-v="log.left">{left}</p>;
  if (!tab) return <>{unread}<div className="wl-page-logbook__group" data-v="log.empty"><Sentence>{log.first}</Sentence><Button press="log.start" onPress={start}>{log.none}</Button></div></>;
  const { top, last, bars, caught } = tab;
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all" aria-labelledby="evenings" data-v="ev.top">
          <h2 className="wl-page-insights-evenings__title" id="evenings">{top.title}</h2>
          {top.say && <p className="wl-page-insights-evenings__say">{top.say}</p>}
          {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
        </section>
        <Section id="evening" title={words.last} place="all" how={last.how} subs={last.says}>
          {last.line && <div data-v="ev.last"><EveningLine {...lineWords} {...last.line} empty={words.none} /></div>}
        </Section>
        <Section id="evening-bars" title={bars.title} place="wide" how={bars.how} subs={bars.sub ? [bars.sub] : []}>
          <div data-v="ev.bars">{bars.chart ? <Bars {...barWords} {...bars.chart} /> : <p className="wl-page-insights__empty">{bars.empty}</p>}</div>
        </Section>
        <Section id="caught" title={words.caught} place="narrow" how={caught.how} subs={[caught.sub]}>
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
      </div>
    </>
  );
}
