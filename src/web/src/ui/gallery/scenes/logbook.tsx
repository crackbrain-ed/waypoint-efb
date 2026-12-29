import { useLayoutEffect } from 'react';
import data from '../../../../../../design-system/line/scenes/logbook.json';
import { Button } from '../../base/Button.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { FlightList, type FlightInColumns, type FlightListProps, type ListedFlight } from '../../data/FlightList.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { Last20Part, type Last20Data } from '../last20Part.tsx';
import { BroughtInPart, How, nothing, OfferPart, type BroughtIn, type HowFacts, type HowWords, type Offer } from '../bookParts.tsx';
import { PickersPart, type PickersData } from '../setPart.tsx';

/** The Logbook on its flights, from data that was worked out once. pages/logbook/logbookScene.test.ts holds the data to the page. */
interface Drawn {
  waiting?: string; working?: { rests: boolean; says: string; left: string };
  unread?: { says: string; why?: string; again: string };
  landings?: Last20Data;
  first?: string;
  start?: string;
  flights?: { count: string; copy: string; left: string | null; rows: FlightInColumns[]; columns: NonNullable<FlightListProps['columns']>; more?: string; pickers: PickersData['pickers'] | null; how: HowFacts & { link: string } };
  imported?: { name: string; rows: ListedFlight[] };
  offer?: Offer;
  previewed?: boolean;
  broughtIn?: BroughtIn;
  dialog?: { title: string; body: string; keep: string; remove: string };
}
const { frame, measured, choices, foot, drawn } = data as unknown as { frame: BookFrame; measured: HowWords; choices: Omit<PickersData, 'pickers'>; foot: string[]; drawn: Record<string, Drawn> };

export const views = Object.keys(drawn);
/** Every view is measured at every size. The pictures of the main one, its upper half and its list, are kept at all, of the others wide, narrow and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'flights' && v !== 'list').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'flights' }: { view?: string }) {
  const { waiting, working, unread, landings, first, start, flights, imported, offer, previewed, broughtIn, dialog } = drawn[view];
  useLayoutEffect(() => {
    if (!foot.includes(view) && view !== 'list') return;
    // The pictures are taken in one page of many sizes, and the chart takes its height a moment later.
    const main = document.querySelector('main')!, down = () => { main.scrollTop = view === 'list' ? main.scrollTop + document.getElementById('flights')!.getBoundingClientRect().top - main.getBoundingClientRect().top : main.scrollHeight; }, sizes = new ResizeObserver(down);
    down();
    sizes.observe(main);
    for (const part of main.children) sizes.observe(part);
    return () => sizes.disconnect();
  }, [view]);
  const begin = start && <div data-v="log.empty"><Button press="log.start" onPress={nothing}>{start}</Button></div>;
  return (
    <BookPage frame={frame} tab="logbook">
      {unread && <div className="wl-page-logbook__group" data-v="log.unread"><Sentence tone="failed" icon="failed" second={unread.why}>{unread.says}</Sentence><div><Button press="log.again" onPress={nothing}>{unread.again}</Button></div></div>}
      {waiting && (
        <div className="wl-page-logbook__group" data-v="log.reading">
          <Sentence tone="working" icon="logbook">{waiting}</Sentence>
          <div className="wl-page-logbook__wide-row" aria-hidden="true">{[0, 1, 2, 3].map((row) => <div className="wl-page-logbook__wait" key={row}>{[0, 1, 2, 3].map((bar) => <span className="wl-page-logbook__bar" key={bar} />)}</div>)}</div>
        </div>
      )}
      {working && <div className="wl-page-logbook__group" data-v="log.waiting"><Sentence tone={working.rests ? 'plain' : 'working'} icon="logbook">{working.says}</Sentence><p className="wl-page-logbook__quiet">{working.left}</p></div>}
      {first && <div className="wl-page-logbook__group"><Sentence>{first}</Sentence>{begin}</div>}
      {landings && <Last20Part {...landings} />}
      {flights?.pickers && <PickersPart {...choices} pickers={flights.pickers} />}
      {flights && (
        <section className="wl-page-insights__section" aria-labelledby="flights">
          <div className="wl-page-insights__head">
            <h2 className="wl-page-logbook__title" id="flights" data-v="log.tabs">{flights.count}</h2>
            <Button kind="link" press="log.copy" onPress={nothing}>{flights.copy}</Button>
            {flights.left && <p className="wl-page-insights__sub" data-v="log.left">{flights.left}</p>}
          </div>
          <div data-v="log.rows"><FlightList rows={flights.rows} columns={flights.columns} press="log.open" onOpen={nothing} /></div>
          {flights.more && <div><Button kind="quiet" press="log.older" onPress={nothing}>{flights.more}</Button></div>}
        </section>
      )}
      {imported && <section aria-label={imported.name} data-v="log.imported"><FlightList rows={imported.rows} press="log.open" onOpen={nothing} /></section>}
      {broughtIn && <BroughtInPart {...broughtIn} words={measured} />}
      {offer && <OfferPart {...offer} previewed={previewed} />}
      {broughtIn && begin}
      {flights && <div data-v="log.how"><How title={flights.how.title} measure={flights.how.measure} said={{ ...measured, link: flights.how.link }} /></div>}
      {dialog && <Dialog title={dialog.title} onClose={nothing} actions={[{ text: dialog.keep, press: 'hist.keep', onPress: nothing }, { text: dialog.remove, press: 'hist.remove', danger: true, onPress: nothing }]}>{dialog.body}</Dialog>}
    </BookPage>
  );
}
export const check = checkBook;
