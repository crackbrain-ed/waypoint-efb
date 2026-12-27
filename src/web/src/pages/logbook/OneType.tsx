// One type, one press from Aircraft: its figures and its limit, its last landings, its airframes and its fuel.
import { useLayoutEffect, useRef } from 'react';
import { typeOf, words, type OneTypePage } from '../../stage/insights/aircraft.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Value } from '../../ui/base/Value.tsx';
import { TrendLine } from '../../ui/data/TrendLine.tsx';
import { useShown } from '../../ui/lib/shown.ts';
import { Measured } from './Measured.tsx';
import type { TabProps } from './tab.ts';
import { TypePlane } from './TypePlane.tsx';
import { Airframes, Fuel, Section } from './typeParts.tsx';
import { useKept } from './useKept.ts';
import { drawnWays, Ways } from './Ways.tsx';

function Trend({ title, sub, chart, note, how, open }: OneTypePage['trend'] & Pick<TabProps, 'open'>) {
  const [picked, pick] = useKept<string | null>('ac.landing', null), points = chart?.points ?? [], [place, { shown }] = useShown(points), { label, ...line } = chart ?? { label: '' };
  // The newest that was recorded is chosen first; the one that was chosen may have left the last 20.
  const first = [...shown].reverse().find((p) => p.value !== null || p.other), value = shown.some((p) => p.id === picked) ? picked! : first?.id ?? '';
  return (
    <Section id="type-trend" title={title.replace('#', `${shown.length}`)} place="all" how={how} sub={sub} at={place}>
      <div data-v="ac.type.trend">{chart ? <TrendLine {...line as typeof chart} label={(n) => label.replace('#', `${n}`)} value={value} press="ac.landing" onPick={pick} onOpen={open} /> : <p className="wl-page-insights__empty">{words.trendFew}</p>}</div>
      {note && <p className="wl-page-insights__sub">{note}</p>}
    </Section>
  );
}

export default function OneType({ view, code, onSub, open }: TabProps) {
  const type = typeOf(view, code), title = useRef<HTMLHeadingElement>(null);
  // The row that was pressed is gone, and the focus with it, or the page has put it on the tab: it goes on at the name of the type, which is read out then.
  useLayoutEffect(() => { const at = document.activeElement ?? document.body; if (at === document.body || at.matches('[role="tab"]')) title.current?.focus(); }, [code]);
  if (!type) return null;
  return (
    <div className="wl-page-logbook">
      <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="one-type">
        <div><Button kind="link" icon="chevron-left" press="ac.back" onPress={() => onSub({ tab: 'aircraft' })}>{words.back}</Button></div>
        <div className="wl-page-insights-aircraft__top">
          <div className="wl-page-insights__head">
            <h2 className="wl-page-insights-aircraft__title" id="one-type" tabIndex={-1} ref={title}>{type.title}</h2>
            <Measured {...type.how} />
            <p className="wl-page-insights__sub"><Ways text={type.sub} ways={type.ways} /></p>
          </div>
          <TypePlane type={type.type} />
          <div data-v="ac.type">
            <ul className="wl-page-insights-aircraft__figures">{type.figures.map(({ id, note, sign, ways, ...f }) => <li key={id}><Value wire={id === 'landing' ? 'ins.g' : 'ac.type.figures'} {...f} {...drawnWays(f.figure, ways)} state={sign ? 'sign' : 'ok'} sign={sign} />{note && <p className="wl-page-insights-aircraft__line">{note}</p>}</li>)}</ul>
            <p className="wl-page-insights-aircraft__limit">{type.limit}</p>
          </div>
        </div>
      </section>
      <Trend {...type.trend} open={open} />
      <Airframes {...type.airframes} />
      <Fuel {...type.fuel} />
    </div>
  );
}
