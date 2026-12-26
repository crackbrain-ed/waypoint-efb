// The Logbook: its tabs, the flights as they are read, and the part that is open. A part comes from tabs/.
import { useContext, useLayoutEffect, useRef } from 'react';
import { BookContext, type Book, type Tab } from '../../book.ts';
import { readingWords } from '../../reading.ts';
import { newestOf, tabNames, words } from '../../stage/logbook.ts';
import { placeLine } from '../../stage/placeLine.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { tabId, Tabs } from '../../ui/form/Tabs.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { missing } from '../around/NoPage.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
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
  const { view, failed, again, change } = useView(book, newestOf(told));
  const sub = placeIn(view, book.sub), { Part, why } = usePart(tabFor(sub.tab)), chosen = markedFor(sub.tab), page = useRef<HTMLDivElement>(null);
  // The page's code may come after the place was pressed; what had the focus is gone then.
  const was = useRef<{ tab: Tab; byTab: boolean } | null>(null);
  useLayoutEffect(() => {
    const last = was.current, byTab = last ? last.byTab || last.tab !== sub.tab : false;
    was.current = { tab: sub.tab, byTab };
    if (last && last.tab === sub.tab) return;
    if ((document.activeElement ?? document.body) === document.body) page.current?.querySelector<HTMLElement>(byTab ? '[role="tab"][aria-selected="true"]' : 'h1')?.focus();
  });
  const tabs = <Tabs tabs={TABS} value={chosen} label={words.tabs} panel={PANEL} press="log.tab" onPick={(id) => book.onSub({ tab: id as Tab })} />, label = tabId(PANEL, chosen);
  const about = placeLine(told, 'logbook'), aboutLine = about && <p className="wl-app-shell__about" data-v="tips">{about}</p>;
  const head = <Head told={told} lost={lost} />;
  const unread = failed && (
    <div className="wl-page-logbook__group" data-v="log.unread">
      <Sentence tone="failed" icon="failed" second={failed}>{words.unread}</Sentence>
      <div><Button kind={view ? 'quiet' : 'filled'} press="log.again" disabled={lost} onPress={again}>{words.again}</Button></div>
    </div>
  );
  const without = why && missing(why), { onSub, open, start, network, approaches, history } = book;
  const props = { view: view!, lost, place, actions, still, onSub, open, start, network, approaches, history, again, change, code: sub.key };
  return (
    <div className="wl-root" ref={page}>
      <AppShell title={words.title} about={about} place={place} nav={nav} header={head}>
        <div className="wl-page-logbook__tabs">{tabs}</div>
        <div className="wl-page-logbook__part" id={PANEL} role="tabpanel" aria-labelledby={label}>
          {unread}
          {/* Until the flights are read every part says the same. */}
          {view ? Part ? <Part {...props} /> : without && <div className="wl-page-logbook__group">{without.sentence}<div>{without.press}</div></div> : !failed && <Waiting lost={lost} />}
        </div>
      </AppShell>
    </div>
  );
}

export default function LogbookPage(props: PageProps) {
  const book = useContext(BookContext);
  return book ? <Logbook {...props} book={book} /> : props.instead;
}
