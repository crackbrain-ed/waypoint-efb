import type { ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Tag } from '../base/Tag.tsx';
import { EveningLine, type EveningLineProps } from '../data/EveningLine.tsx';
import { How, nothing, type HowFacts, type HowWords } from './bookParts.tsx';
import { DotsPart, StepsPart, type DotsData, type EveningWords, type StepsData } from './eveningParts.tsx';
import { RhythmPart, type RhythmData } from './passportPart.tsx';

/** The tab Evenings, from data that was worked out once. pages/logbook/eveningsScene.test.ts holds both to the page. */
export interface EveningsDrawn {
  left: string | null;
  tab: {
    top: { quiet: string | null; title: string; say: string | null };
    last: { says: string[]; steps: StepsData | null; line: Pick<EveningLineProps, 'label' | 'pieces' | 'marks'> & { said: string } | null; how: HowFacts };
    bars: { title: string; says: string[]; chart: DotsData | null; how: HowFacts };
    caught: { sub: string; items: { title: string; detail: string; badge: string; when: string }[]; how: HowFacts };
  } | null;
  rhythm?: RhythmData['rhythm'];
}
export interface EveningsData extends EveningWords {
  words: Record<'last' | 'caught' | 'none', string>; lineWords: Pick<EveningLineProps, 'head' | 'signs'>; measured: HowWords; first: string; start: string;
}

export function EveningsPart({ data: { words, lineWords, measured, first, start, ...shared }, drawn: { left, tab, rhythm } }: { data: EveningsData; drawn: EveningsDrawn }) {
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
          {top.quiet && <p className="wl-page-logbook__quiet">{top.quiet}</p>}
          <h2 className="wl-page-insights-evenings__title" id="evenings">{top.title}</h2>
          {top.say && <p className="wl-page-insights-evenings__say">{top.say}</p>}
        </section>
        {section('evening', words.last, 'all', last.how, last.says, (
          <>
            {last.steps && <StepsPart {...last.steps} words={shared} />}
            {last.line && (({ said, ...line }) => <div data-v="ev.last"><p>{said}</p><EveningLine {...lineWords} {...line} empty={words.none} /></div>)(last.line)}
          </>
        ))}
        {section('evening-bars', bars.title, 'all', bars.how, bars.says, bars.chart && <DotsPart {...bars.chart} words={shared} />)}
        {section('caught', words.caught, 'wide', caught.how, [caught.sub], (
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
        {rhythm && <RhythmPart {...rhythm} />}
      </div>
    </>
  );
}
