import { useLayoutEffect, useState } from 'react';
import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights-set.json';
import { Button } from '../../base/Button.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { Value } from '../../base/Value.tsx';
import { FlightList, type FlightInColumns, type FlightListProps } from '../../data/FlightList.tsx';
import { TrendLine, type TrendLineProps } from '../../data/TrendLine.tsx';
import { SelectBox, type SelectOption } from '../../form/SelectBox.tsx';
import { apart } from '../apart.ts';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { nothing } from '../bookParts.tsx';
import { PickersPart, type PickersData } from '../setPart.tsx';

/** The flights behind a number, from data that was worked out once. pages/logbook/setScene.test.ts holds the data to the page. */
interface Drawn {
  title: string; lead: string | null; cant?: true; reading?: string; unread?: string; none?: true;
  pickers: PickersData['pickers'] | null; loose: { key: string; text: string; name: string }[];
  middles: { facts: { id: string; label: string; figure?: string; unit?: string; sign?: string; under?: string }[]; notes: string[] } | { says: string } | null;
  left: string[];
  points: { measure: SelectOption; options: SelectOption[]; empty?: string; drawn?: { chart: Omit<TrendLineProps, 'label' | 'value' | 'press' | 'onPick' | 'onOpen' | 'open'>; label: string; note: string | null } } | null;
  flights: { title: string; rows: FlightInColumns[]; more: string | null } | null;
}
type Words = Record<'back' | 'all' | 'unread' | 'again' | 'show' | 'open' | 'copy', string>;
const { frame } = book as unknown as { frame: BookFrame };
const { words, choices, columns, drawn } = data as unknown as { words: Words; choices: Omit<PickersData, 'pickers'>; columns: NonNullable<FlightListProps['columns']>; drawn: Record<string, Drawn> };

export const views = [...Object.keys(drawn), 'list'];
/** Only the ring moves, and it keeps its still picture itself. */
export const stillElsewhere = true;
/** Every view is measured at every size. The pictures of the main one are kept at all, of the others wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'late').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'late' }: { view?: string }) {
  const { title, lead, cant, reading, unread, none, pickers, loose, middles, left, points, flights } = drawn[view === 'list' ? 'late' : view], [picked, pick] = useState('');
  useLayoutEffect(() => {
    if (view !== 'list') return;
    // The pictures are taken in one page of many sizes, and the drawing takes its height a moment later.
    const main = document.querySelector('main')!, down = () => { main.scrollTop += document.getElementById('flights')!.getBoundingClientRect().top - main.getBoundingClientRect().top; }, sizes = new ResizeObserver(down);
    down();
    sizes.observe(main);
    for (const part of main.children) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  const all = <div><Button kind="quiet" press="fs.all" onPress={nothing}>{words.all}</Button></div>, chart = points?.drawn;
  return (
    <BookPage frame={frame} tab="logbook">
      <section className="wl-page-insights__section" aria-labelledby="set">
        <div><Button kind="link" icon="chevron-left" press="fs.back" onPress={nothing}>{words.back}</Button></div>
        <div data-v="fs.head" aria-live="polite"><h2 className="wl-page-insights__answer" id="set" tabIndex={-1}>{title}</h2>{lead && <p className="wl-page-insights-set__lead">{lead}</p>}</div>
      </section>
      {cant ? all : (
        <div className="wl-page-insights__section" aria-busy={reading ? true : undefined}>
          {pickers && <PickersPart {...choices} pickers={pickers} />}
          {loose.length > 0 && <ul className="wl-page-insights-set__loose">{loose.map(({ key, text, name }) => <li className="wl-page-insights-set__off" key={key}><Button kind="link" icon="x" start press="fs.off" name={name} onPress={nothing}>{text}</Button></li>)}</ul>}
          {unread && <Sentence tone="failed" icon="failed" second={unread}>{words.unread}</Sentence>}
          {unread && <div><Button press="fs.again" onPress={nothing}>{words.again}</Button></div>}
          {reading && <Sentence tone="working" icon="logbook">{reading}</Sentence>}
          {middles && (
            <div className="wl-page-insights-set__middles" data-v="fs.middles">
              {'says' in middles ? <p className="wl-page-logbook__quiet">{middles.says}</p> : (
                <>
                  <ul className="wl-page-insights__figures">{middles.facts.map(({ id, sign, under, ...f }) => <li key={id}><Value wire="fs.middles" {...f} state={sign ? 'sign' : 'ok'} sign={sign} under={under ? { text: under, whole: true } : undefined} /></li>)}</ul>
                  {middles.notes.map((n) => <p className="wl-page-insights__sub" key={n}>{n}</p>)}
                </>
              )}
            </div>
          )}
          {left.map((n) => <p className="wl-page-insights__sub" data-v="fs.left" key={n}>{n}</p>)}
        </div>
      )}
      {none && all}
      {points && (
        <section className="wl-page-insights__section" aria-label={words.show}>
          <div className="wl-page-insights-set__show"><SelectBox label={words.show} placeholder="" value={points.measure} options={points.options} words={{ ...choices.list, count: String }} press="fs.measure" onPick={nothing} /></div>
          <div data-v="fs.points">
            {chart ? <TrendLine {...chart.chart} label={() => chart.label} value={picked} press="fs.point" onPick={pick} onOpen={nothing} open={{ text: words.open, press: 'fs.landing' }} /> : <p className="wl-page-insights__empty">{points.empty}</p>}
            {chart?.note && <p className="wl-page-insights__sub">{chart.note}</p>}
          </div>
        </section>
      )}
      {flights && (
        <section className="wl-page-insights__section" aria-labelledby="flights">
          <div className="wl-page-insights__head"><h2 className="wl-page-logbook__title" id="flights">{flights.title}</h2><Button kind="link" press="log.copy" onPress={nothing}>{words.copy}</Button></div>
          <div data-v="log.rows"><FlightList rows={flights.rows} columns={columns} press="log.open" onOpen={nothing} /></div>
          {flights.more && <div><Button kind="quiet" press="log.older" onPress={nothing}>{flights.more}</Button></div>}
        </section>
      )}
    </BookPage>
  );
}

export const check = (): string[] => [...checkBook(), ...apart()];
