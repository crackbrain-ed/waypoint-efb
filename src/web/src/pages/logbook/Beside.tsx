// Under a flight: another one of its type, the first of the list until the pilot chooses, read once this page is drawn, its height and its values beside those of the open one.
import { useCallback } from 'react';
import { besideOf, besideWords as words, choicesOf } from '../../stage/insights/beside.ts';
import type { FlightPage } from '../../state.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Icon } from '../../ui/base/Icon.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { TwoHeights } from '../../ui/data/TwoHeights.tsx';
import { SelectBox } from '../../ui/form/SelectBox.tsx';
import type { TabProps } from './tab.ts';
import { useKept, useReading } from './useKept.ts';
import { useRead } from './useRead.ts';

const LIST = { close: words.close, reading: words.reading, none: '', most: '', count: String };
type Calls = Pick<TabProps, 'flightPage' | 'down' | 'lost'>;

function Other({ page, id, newest, flightPage, down, lost }: Calls & { page: FlightPage; id: string; newest: string }) {
  const read = useCallback(() => flightPage(id), [flightPage, id]), { told: other, failed, again } = useRead(read, newest);
  useReading(!other && !failed);
  const told = other && besideOf(page, other);
  return (
    <>
      {!other && !failed && <Sentence tone="working" icon="logbook" work={!lost}>{words.reading}</Sentence>}
      {failed && (
        <div className="wl-page-logbook__group">
          <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>
          <div><Button kind="quiet" press="fl.beside.again" disabled={lost} onPress={again}>{words.again}</Button></div>
        </div>
      )}
      {told && (
        <>
          <TwoHeights {...told.heights} />
          {told.notes.map((text) => <p className="wl-page-logbook__quiet" key={text}>{text}</p>)}
          <table className="wl-page-insights-flight__table wl-page-insights-flight__table--beside" aria-labelledby="flight-beside">
            <thead><tr><th className="wl-page-insights-flight__over" scope="col"><span className="wl-said">{words.value}</span></th>{told.names.map((name) => <th className="wl-page-insights-flight__over" scope="col" key={name}>{name}</th>)}</tr></thead>
            <tbody>{told.rows.map((r) => (
              <tr key={r.id}>
                <th className="wl-page-insights-flight__name" scope="row">{r.name}{r.notes.map((note) => <span className="wl-page-insights-flight__note" key={note}> {note}</span>)}</th>
                <td className="wl-page-insights-flight__cell" data-quiet={r.own.missing || undefined}>{r.own.missing ? r.own.text : <b>{r.own.text}</b>}</td>
                <td className="wl-page-insights-flight__cell" data-quiet={r.other.missing || undefined}>{r.other.text}</td>
              </tr>
            ))}</tbody>
          </table>
        </>
      )}
      <div><Button kind="link" start press="fl.beside.open" onPress={() => down({ tab: 'logbook', flight: id })}>{words.open}<Icon name="chevron-right" size={18} /></Button></div>
    </>
  );
}

export function Beside({ page, ...calls }: Calls & { page: FlightPage; newest: string }) {
  const choices = choicesOf(page);
  const [kept, keep] = useKept<string | null>('beside', null), chosen = choices.find((c) => c.id === kept) ?? choices[0];
  if (!chosen) return null;
  return (
    <section className="wl-page-logbook__all wl-page-insights__section" aria-labelledby="flight-beside" id="beside" data-v="fl.beside">
      <div className="wl-page-insights-flight__beside">
        <h2 className="wl-page-logbook__title" id="flight-beside">{words.title}</h2>
        <SelectBox label={words.label} explain={words.explain} placeholder="" value={{ id: chosen.id, text: chosen.text }} options={choices} words={LIST} press="fl.beside.pick" onPick={keep} />
      </div>
      <Other page={page} id={chosen.id} {...calls} key={chosen.id} />
    </section>
  );
}
