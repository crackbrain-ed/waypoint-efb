import { useLayoutEffect } from 'react';
import data from '../../../../../../design-system/line/scenes/logbook.json';
import { Button } from '../../base/Button.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { Value } from '../../base/Value.tsx';
import { FlightList, type ListedFlight } from '../../data/FlightList.tsx';
import { HowMeasured, type HowMeasuredProps } from '../../data/HowMeasured.tsx';
import { TrendLine, type TrendLineProps } from '../../data/TrendLine.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';

/** The Logbook on its flights, from data that was worked out once. pages/logbook/logbookScene.test.ts holds the data to the page. */
interface Fact { id: string; label: string; figure: string | null; unit?: string; sign?: string }
interface Press { press: string; text: string }
interface Step { reading?: { text: string; share?: number; count: string }; lines: string[]; alert?: string; caption?: string; facts?: Fact[]; main?: Press; leave?: Press }
interface Drawn {
  waiting?: string;
  unread?: { says: string; why: string; again: string };
  landings?: { line: Omit<TrendLineProps, 'points' | 'value' | 'label' | 'press' | 'onPick'>; label: string; points: TrendLineProps['points']; first: string; lead: { label: string; figure: string | null; unit?: string; say: string | null } };
  first?: string;
  start?: string;
  flights?: { name: string; count: string; left: string | null; rows: ListedFlight[]; how: How };
  imported?: { name: string; rows: ListedFlight[] };
  offer?: Step & { title: string; body: string };
  previewed?: boolean;
  broughtIn?: { title: string; lines: string[]; facts: Fact[]; again: Press; how: How; ask: string };
  dialog?: { title: string; body: string; keep: string; remove: string };
}
type How = Pick<HowMeasuredProps, 'title' | 'measure'>;
const { frame, measured, foot, drawn } = data as unknown as { frame: BookFrame; measured: { link: string; close: string; words: HowMeasuredProps['words'] }; foot: string[]; drawn: Record<string, Drawn> };

export const views = Object.keys(drawn);
/** Every view is measured at every size. The pictures of the main one are kept at all, of the others wide, narrow and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'flights').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

const nothing = () => {};
const How = (how: How) => <HowMeasured label={measured.link} {...how} words={measured.words} close={measured.close} press="log.measured" />;
const Facts = ({ facts }: { facts: Fact[] }) => <ul className="wl-page-logbook__facts">{facts.map(({ id, ...f }) => <li className="wl-page-logbook__fact" key={id}><Value wire="hist.facts" {...f} state={f.sign ? 'sign' : 'ok'} /></li>)}</ul>;
const Steps = ({ reading, lines, alert, caption, facts }: Step) => (
  <>
    {reading && <div className="wl-page-logbook__reading" data-act="act.history"><Sentence tone="working" icon="import" share={reading.share}>{reading.text}</Sentence><span className="wl-page-logbook__quiet">{reading.count}</span></div>}
    {lines.map((text) => <p key={text}>{text}</p>)}
    {alert && <Sentence tone="caution" icon="needs-you">{alert}</Sentence>}
    {caption && <h3 className="wl-page-logbook__quiet">{caption}</h3>}
    {facts && <Facts facts={facts} />}
  </>
);
const press = ({ press: id, text }: Press, kind: 'quiet' | 'link' = 'quiet') => <Button kind={kind} press={id} onPress={nothing}>{text}</Button>;

export default function Scene({ view = 'flights' }: { view?: string }) {
  const { waiting, unread, landings, first, start, flights, imported, offer, previewed, broughtIn, dialog } = drawn[view];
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
      {first && <div className="wl-page-logbook__group"><Sentence>{first}</Sentence>{begin}</div>}
      {landings && (
        <section className="wl-page-logbook__group">
          <div className="wl-page-logbook__lead"><LeadValue wire="log.lead" label={landings.lead.label} figure={landings.lead.figure} unit={landings.lead.unit} />{landings.lead.say && <div data-v="log.say"><Sentence>{landings.lead.say}</Sentence></div>}</div>
          <div className="wl-page-logbook__wide-row" data-v="log.trend"><TrendLine {...landings.line} label={(n) => landings.label.replace('#', `${n}`)} points={landings.points} value={landings.first} press="log.pick" onPick={nothing} onOpen={nothing} /></div>
        </section>
      )}
      {flights && (
        <section aria-label={flights.name}>
          <div className="wl-page-logbook__head"><div><p data-v="log.tabs">{flights.count}</p>{flights.left && <p data-v="log.left">{flights.left}</p>}</div><div data-v="log.how"><How {...flights.how} /></div></div>
          <div data-v="log.rows"><FlightList rows={flights.rows} press="log.open" onOpen={nothing} /></div>
        </section>
      )}
      {imported && <section aria-label={imported.name} data-v="log.imported"><FlightList rows={imported.rows} press="log.open" onOpen={nothing} /></section>}
      {broughtIn && (
        <section className="wl-page-logbook__group" aria-label={broughtIn.title} data-v="hist.in">
          <div className="wl-page-logbook__head"><h2 className="wl-page-logbook__title">{broughtIn.title}</h2><How {...broughtIn.how} /></div>
          {broughtIn.lines.map((text) => <p className="wl-page-logbook__text" key={text}>{text}</p>)}
          <Facts facts={broughtIn.facts} />
          <div className="wl-page-logbook__presses">{press(broughtIn.again)}<Button kind="link" press="hist.ask" onPress={nothing}>{broughtIn.ask}</Button></div>
        </section>
      )}
      {offer && (
        <section className="wl-page-logbook__group" aria-label={offer.title} data-v="hist.offer">
          <h2 className="wl-page-logbook__title">{offer.title}</h2>
          <p className="wl-page-logbook__text">{offer.body}</p>
          <div className="wl-page-logbook__group" data-v={previewed ? 'hist.preview' : undefined}><Steps {...offer} /></div>
          <div className="wl-page-logbook__presses">{offer.main && press(offer.main)}{offer.leave && press(offer.leave, 'link')}</div>
        </section>
      )}
      {broughtIn && begin}
      {dialog && <Dialog title={dialog.title} onClose={nothing} actions={[{ text: dialog.keep, press: 'hist.keep', onPress: nothing }, { text: dialog.remove, press: 'hist.remove', danger: true, onPress: nothing }]}>{dialog.body}</Dialog>}
    </BookPage>
  );
}
export const check = checkBook;
