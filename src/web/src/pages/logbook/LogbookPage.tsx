// The Logbook: its tabs, the flights as they are read, and the part that is open. A part comes from tabs/, else it is today's.
import { useContext, useLayoutEffect, useRef, useState } from 'react';
import { BannerPlace } from '../../bannerPlace.ts';
import { BookContext, type Book, type Tab } from '../../book.ts';
import { readingWords } from '../../reading.ts';
import { newestOf, tabNames, words } from '../../stage/logbook.ts';
import { placeLine } from '../../stage/placeLine.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { tabId, Tabs } from '../../ui/form/Tabs.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { Newer } from '../around/Lines.tsx';
import { Head, Sim, Today } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { Before, Rest } from './Before.tsx';
import { markedFor, placeIn, tabFor } from './tab.ts';
import { usePart } from './usePart.ts';
import { useView } from './useView.ts';

const PANEL = 'logbook-part', TABS = Object.entries(tabNames).map(([id, text]) => ({ id, text }));

/** The ring, and rows the size of what is coming. */
const Waiting = ({ lost }: { lost: boolean }) => (
  <div className="wl-page-logbook__group" data-v="log.reading">
    <Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence>
    <div className="wl-page-logbook__wide-row" aria-hidden="true">{[0, 1, 2, 3].map((row) => <div className="wl-page-logbook__wait" key={row}>{[0, 1, 2, 3].map((bar) => <span className="wl-page-logbook__bar" key={bar} />)}</div>)}</div>
  </div>
);

function Logbook({ told, lost, place, actions, still, nav, book }: PageProps & { book: Book }) {
  const { view, failed, again, change, calls } = useView(book, newestOf(told));
  const sub = placeIn(view, book.sub), entry = tabFor(sub.tab), Part = usePart(entry), chosen = markedFor(sub.tab), page = useRef<HTMLDivElement>(null), [above, setAbove] = useState<HTMLElement | null>(null);
  // The page's code may come after the place was pressed, and the frame changes with the part: what had the focus is gone then.
  const today = view !== null && Part === null, gone = view && !today ? entry?.rest?.(view, (tab) => !!tabFor(tab)) ?? null : null;
  const frame = today ? 'today' : gone ? 'both' : 'new', was = useRef<{ tab: Tab; frame: string; byTab: boolean } | null>(null);
  useLayoutEffect(() => {
    const last = was.current, byTab = last ? last.byTab || last.tab !== sub.tab : false;
    was.current = { tab: sub.tab, frame, byTab };
    if (last && last.tab === sub.tab && last.frame === frame) return;
    if ((document.activeElement ?? document.body) === document.body) page.current?.querySelector<HTMLElement>(byTab ? '[role="tab"][aria-selected="true"]' : 'h1')?.focus();
  });
  const tabs = <Tabs tabs={TABS} value={chosen} label={words.tabs} panel={PANEL} press="log.tab" onPick={(id) => book.onSub({ tab: id as Tab })} />, label = tabId(PANEL, chosen);
  const about = placeLine(told, 'logbook'), aboutLine = about && <p className="wl-app-shell__about" data-v="tips">{about}</p>;
  const head = <Head told={told} lost={lost} />, headOfToday = <><Newer told={told} lost={lost} place={place} page="logbook" />{head}</>;
  const unread = failed && (
    <div className="wl-page-logbook__group" data-v="log.unread">
      <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>
      <div><Button kind={view ? 'quiet' : 'filled'} press="log.again" disabled={lost} onPress={again}>{words.again}</Button></div>
    </div>
  );
  // Until the flights are read every part says the same. Today's page draws what has no part of its own, or whose code did not come.
  if (today) return <div ref={page}><Today nav={nav} head={headOfToday} sim={<Sim told={told} />}><Before today={book.today} calls={calls} tabs={<>{aboutLine}{tabs}</>} panel={PANEL} label={label} /></Today></div>;
  const { onSub, open, start, network, approaches, history } = book;
  const props = { view: view!, lost, place, actions, still, onSub, open, start, network, approaches, history, again, change, code: sub.key };
  // The new part above and the rest of today's under it, in one page that scrolls.
  if (gone) {
    return (
      <div ref={page}>
        <Today nav={nav} head={headOfToday} sim={<Sim told={told} />}>
          <div className="wl-page-logbook__both">
            {/* A lost connection, the countdown and a question stand over everything, also over the new part. */}
            <div className="wl-page-logbook__both-lines" ref={setAbove} />
            <div className="wl-root wl-page-logbook__both-new wl-page-logbook__both-tabs"><h1 className="wl-said" tabIndex={-1}>{words.title}</h1>{aboutLine}{tabs}</div>
            <div id={PANEL} role="tabpanel" aria-labelledby={label}>
              {unread && <div className="wl-root wl-page-logbook__both-new">{unread}</div>}
              {Part && <Part {...props} rest={<BannerPlace value={above}><Rest today={book.today} calls={calls} gone={gone} /></BannerPlace>} />}
            </div>
          </div>
        </Today>
      </div>
    );
  }
  return (
    <div className="wl-root" ref={page}>
      <AppShell title={words.title} about={about} place={place} nav={nav} header={head}>
        <div className="wl-page-logbook__tabs">{tabs}</div>
        <div className="wl-page-logbook__part" id={PANEL} role="tabpanel" aria-labelledby={label}>
          {unread}
          {view ? Part && <Part {...props} /> : !failed && <Waiting lost={lost} />}
        </div>
      </AppShell>
    </div>
  );
}

export default function LogbookPage(props: PageProps) {
  const book = useContext(BookContext);
  return book ? <Logbook {...props} book={book} /> : props.today;
}
