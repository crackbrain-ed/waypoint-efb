import { useLayoutEffect } from 'react';
import data from '../../../../../../design-system/line/scenes/logbook.json';
import { Button } from '../../base/Button.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { FlightList, type ListedFlight } from '../../data/FlightList.tsx';
import { TrendLine, type TrendLineProps } from '../../data/TrendLine.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { BroughtInPart, How, nothing, OfferPart, type BroughtIn, type HowFacts, type HowWords, type Offer } from '../bookParts.tsx';

/** The Logbook on its flights, from data that was worked out once. pages/logbook/logbookScene.test.ts holds the data to the page. */
interface Drawn {
  waiting?: string; working?: { rests: boolean; says: string; left: string };
  unread?: { says: string; why: string; again: string };
  landings?: { line: Omit<TrendLineProps, 'points' | 'value' | 'label' | 'press' | 'onPick'>; label: string; points: TrendLineProps['points']; first: string; lead: { label: string; figure: string | null; unit?: string; say: string | null } };
  first?: string;
  start?: string;
  flights?: { name: string; count: string; left: string | null; rows: ListedFlight[]; how: HowFacts };
  imported?: { name: string; rows: ListedFlight[] };
  offer?: Offer;
  previewed?: boolean;
  broughtIn?: BroughtIn;
  dialog?: { title: string; body: string; keep: string; remove: string };
}
const { frame, measured, foot, drawn } = data as unknown as { frame: BookFrame; measured: HowWords; foot: string[]; drawn: Record<string, Drawn> };

export const views = Object.keys(drawn);
/** Every view is measured at every size. The pictures of the main one are kept at all, of the others wide, narrow and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'flights').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

export default function Scene({ view = 'flights' }: { view?: string }) {
  const { waiting, working, unread, landings, first, start, flights, imported, offer, previewed, broughtIn, dialog } = drawn[view];
  useLayoutEffect(() => {
    if (!foot.includes(view)) return;
    // The pictures are taken in one page of many sizes, and the chart takes its height a moment later.
    const main = document.querySelector('main')!, down = () => { main.scrollTop = main.scrollHeight; }, sizes = new ResizeObserver(down);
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
      {landings && (
        <section className="wl-page-logbook__group">
          <div className="wl-page-logbook__lead"><LeadValue wire="log.lead" label={landings.lead.label} figure={landings.lead.figure} unit={landings.lead.unit} />{landings.lead.say && <div data-v="log.say"><Sentence>{landings.lead.say}</Sentence></div>}</div>
          <div className="wl-page-logbook__wide-row" data-v="log.trend"><TrendLine {...landings.line} label={(n) => landings.label.replace('#', `${n}`)} points={landings.points} value={landings.first} press="log.pick" onPick={nothing} onOpen={nothing} /></div>
        </section>
      )}
      {flights && (
        <section aria-label={flights.name}>
          <div className="wl-page-logbook__head"><div><p data-v="log.tabs">{flights.count}</p>{flights.left && <p data-v="log.left">{flights.left}</p>}</div><div data-v="log.how"><How {...flights.how} said={measured} /></div></div>
          <div data-v="log.rows"><FlightList rows={flights.rows} press="log.open" onOpen={nothing} /></div>
        </section>
      )}
      {imported && <section aria-label={imported.name} data-v="log.imported"><FlightList rows={imported.rows} press="log.open" onOpen={nothing} /></section>}
      {broughtIn && <BroughtInPart {...broughtIn} words={measured} />}
      {offer && <OfferPart {...offer} previewed={previewed} />}
      {broughtIn && begin}
      {dialog && <Dialog title={dialog.title} onClose={nothing} actions={[{ text: dialog.keep, press: 'hist.keep', onPress: nothing }, { text: dialog.remove, press: 'hist.remove', danger: true, onPress: nothing }]}>{dialog.body}</Dialog>}
    </BookPage>
  );
}
export const check = checkBook;
