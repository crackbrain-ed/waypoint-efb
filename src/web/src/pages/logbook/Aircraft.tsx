// Aircraft: how each type is landed, the types with their figures, what the words mean, and the airframes and fuel of the type that is flown most.
import { aircraftOf, meaning, words } from '../../stage/insights/aircraft.ts';
import { leftOut, words as log } from '../../stage/logbook.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { TypeStrips } from '../../ui/data/TypeStrips.tsx';
import type { TabProps } from './tab.ts';
import { TypePlane } from './TypePlane.tsx';
import { Airframes, Fuel, Section } from './typeParts.tsx';

export default function Aircraft({ view, start, onSub }: TabProps) {
  const tab = aircraftOf(view), left = leftOut(view), unread = left && <p data-v="log.left">{left}</p>;
  if (!tab) return <>{unread}<div className="wl-page-logbook__group" data-v="log.empty"><Sentence>{log.first}</Sentence><Button press="log.start" onPress={start}>{log.none}</Button></div></>;
  const { top, rates, types, airframes, fuel } = tab;
  return (
    <>
      {unread}
      <div className="wl-page-logbook">
        <section className="wl-page-logbook__all" aria-labelledby="aircraft" data-v="ac.top">
          <h2 className="wl-page-insights-aircraft__title" id="aircraft">{top.title}</h2>
          {top.say && <p className="wl-page-insights-aircraft__say">{top.say}</p>}
          {top.note && <p className="wl-page-insights__sub">{top.note}</p>}
        </section>
        <Section id="type-rates" title={words.rates} place="wide" how={rates.how} sub={rates.sub}>
          <div data-v="ac.rates">{rates.chart ? <TypeStrips {...rates.chart} empty={words.few} /> : <p className="wl-page-insights__empty">{words.few}</p>}</div>
          {rates.left && <p className="wl-page-insights__sub">{rates.left}</p>}
        </Section>
        <Section id="types" title={words.types} place="narrow" how={types.how} sub={types.sub}>
          <ul data-v="ac.types">
            {types.rows.map((t) => (
              <li key={t.key}>
                <button type="button" className="wl-page-insights-aircraft__type" data-press="ac.open" onClick={() => onSub({ tab: 'type', key: t.key })}>
                  <TypePlane type={t.type} />
                  <span><b className="wl-page-insights-aircraft__name">{t.name}</b>{t.lines.map((line) => <span className="wl-page-insights-aircraft__line" key={line}>{line}</span>)}</span>
                  <Icon name="chevron-right" size={18} />
                </button>
              </li>
            ))}
          </ul>
        </Section>
        <Section id="words" title={words.meaning} place="all">
          <ul className="wl-page-insights-aircraft__words">{meaning.map((m) => <li key={m.name}><b>{m.name}</b> <span className="wl-page-logbook__quiet">{m.range}</span><p>{m.text}</p></li>)}</ul>
        </Section>
        <Airframes {...airframes} />
        <Fuel {...fuel} />
      </div>
    </>
  );
}
