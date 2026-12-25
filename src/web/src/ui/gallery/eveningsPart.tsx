import type { ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Tag } from '../base/Tag.tsx';
import { Bars, type BarColumn, type BarsProps } from '../data/Bars.tsx';
import { EveningLine, type EveningLineProps } from '../data/EveningLine.tsx';
import { How, nothing, type HowFacts, type HowWords } from './bookParts.tsx';

/** The tab Evenings, from data that was worked out once. pages/logbook/eveningsScene.test.ts holds both to the page. */
type Columns = Extract<BarsProps, { columns: readonly BarColumn[] }>;
export interface EveningsDrawn {
  left: string | null;
  tab: {
    top: { title: string; say: string | null; note: string | null };
    last: { says: string[]; line: Pick<EveningLineProps, 'label' | 'pieces' | 'marks'> | null; how: HowFacts };
    bars: { title: string; sub: string | null; empty: string | null; chart: Pick<Columns, 'label' | 'columns' | 'marked' | 'ticks'> | null; how: HowFacts };
    caught: { sub: string; items: { title: string; detail: string; badge: string; when: string }[]; how: HowFacts };
  } | null;
}
export interface EveningsData {
  words: Record<'last' | 'caught' | 'none', string>; lineWords: Pick<EveningLineProps, 'head' | 'signs'>; barWords: Pick<Columns, 'head' | 'bar' | 'line' | 'none'>; measured: HowWords; first: string; start: string;
}

export function EveningsPart({ data: { words, lineWords, barWords, measured, first, start }, drawn: { left, tab } }: { data: EveningsData; drawn: EveningsDrawn }) {
  const unread = left && <p data-v="log.left">{left}</p>;
  if (!tab) return <>{unread}<div className="wl-page-logbook__group" data-v="log.empty"><Sentence>{first}</Sentence><Button press="log.start" onPress={nothing}>{start}</Button></div></>;
  const { top, last, bars, caught } = tab;
  const section = (id: string, title: string, place: string, how: HowFacts, subs: readonly string[], children?: ReactNode) => (
    <section className={`wl-page-logbook__${place} wl-page-insights__section`} aria-labelledby={id}>
      <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id={id}>{title}</h2><How {...how} said={measured} />{subs.map((text) => <p className="wl-page-insights__sub" key={text}>{text}</p>)}</div>
      {children}
    </section>
  );
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all" aria-labelledby="evenings" data-v="ev.top">
          <h2 className="wl-page-insights-evenings__title" id="evenings">{top.title}</h2>
          {top.say && <p className="wl-page-insights-evenings__say">{top.say}</p>}
          {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
        </section>
        {section('evening', words.last, 'all', last.how, last.says, last.line && <div data-v="ev.last"><EveningLine {...lineWords} {...last.line} empty={words.none} /></div>)}
        {section('evening-bars', bars.title, 'wide', bars.how, bars.sub ? [bars.sub] : [], <div data-v="ev.bars">{bars.chart ? <Bars {...barWords} {...bars.chart} /> : <p className="wl-page-insights__empty">{bars.empty}</p>}</div>)}
        {section('caught', words.caught, 'narrow', caught.how, [caught.sub], (
          <ul data-v="ev.caught">
            {caught.items.map((item, i) => (
              <li className="wl-page-insights-evenings__catch" key={i}>
                <span><b className="wl-page-insights-evenings__what">{item.title}</b>{item.detail && <span className="wl-page-insights-evenings__detail">{item.detail}</span>}</span>
                <span className="wl-page-insights-evenings__when">{item.when}</span>
                <Tag tone="muted">{item.badge}</Tag>
              </li>
            ))}
          </ul>
        ))}
      </div>
    </>
  );
}
