// The Logbook: its tabs, the flights as they are read, and the part that is open. A part comes from tabs/.
import { useContext, useLayoutEffect, useRef } from 'react';
import { BookContext, type Book, type Kept, type Sub, type Tab } from '../../book.ts';
import { pageKeyOf } from '../../bookAddress.ts';
import { unreadSay } from '../../phrases.ts';
import { readingWords } from '../../reading.ts';
import { isRecording, newestOf, tabNames, waitingSay, words } from '../../stage/logbook.ts';
import { placeLine } from '../../stage/placeLine.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { tabId, Tabs } from '../../ui/form/Tabs.tsx';
import { useGlides } from '../../ui/lib/glide.ts';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { missing } from '../around/NoPage.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { Safe } from '../Safe.tsx';
import { isDown, markedFor, partFor, placeIn, type TabEntry, type TabProps } from './tab.ts';
import { usePart } from './usePart.ts';
import { useView } from './useView.ts';
import { WayContext } from './Ways.tsx';

const PANEL = 'logbook-part', TABS = Object.entries(tabNames).map(([id, text]) => ({ id, text }));

/** The ring, and rows the size of what is coming. */
const Waiting = ({ lost }: { lost: boolean }) => (
  <div className="wl-page-logbook__group" data-v="log.reading">
    <Sentence tone="working" icon="logbook" work={!lost}>{readingWords('logbook')}</Sentence>
    <div className="wl-page-logbook__wide-row" aria-hidden="true">{[0, 1, 2, 3].map((row) => <div className="wl-page-logbook__wait" key={row}>{[0, 1, 2, 3].map((bar) => <span className="wl-page-logbook__bar" key={bar} />)}</div>)}</div>
  </div>
);

const panelIn = (page: HTMLElement) => page.querySelector<HTMLElement>('[role="tabpanel"]')!;
const pressed = (page: HTMLElement, press: string) => [...panelIn(page).querySelectorAll<HTMLElement>('[data-press]')].filter((e) => e.dataset.press === press);
/** Where a page is left: how far down it was, and which of its presses led away. */
function leftAt(page: HTMLElement): Kept['left'] {
  const by = document.activeElement?.closest<HTMLElement>('[data-press]'), press = (panelIn(page).contains(by ?? null) && by?.dataset.press) || null;
  return { scroll: page.querySelector('main')?.scrollTop ?? 0, press, nth: press ? pressed(page, press).indexOf(by!) : 0 };
}

function Logbook({ told, lost, place, actions, still, nav, book }: PageProps & { book: Book }) {
  const { view: read, failed, again, change } = useView(book, newestOf(told)), waiting = read && !read.unread ? waitingSay(read, isRecording(told)) : null;
  // A book that is read in part is not shown yet.
  const view = read?.unread ? null : read;
  const sub = placeIn(view, book.sub), entry = partFor(sub)!, { Part, why } = usePart(entry), chosen = markedFor(sub.tab), page = useRef<HTMLDivElement>(null), panel = useRef<HTMLDivElement>(null);
  useGlides(panel);
  // The page's code may come after the place was pressed; what had the focus is gone then.
  // Another set or another choice in the place of the open one is the same page: what was pressed on it keeps the focus.
  const id = `${book.depth} ${sub.set === undefined ? pageKeyOf(sub) : 'set'}`, asked = useRef<TabProps['asked']>(null), was = useRef<{ id: string; part: TabEntry['id']; depth: number } | null>(null), growing = useRef<MutationObserver | null>(null);
  useLayoutEffect(() => () => growing.current?.disconnect(), []);
  useLayoutEffect(() => {
    const last = was.current, at = page.current!, { kept } = book, { left } = kept, under = isDown(sub), step = (last !== null || !!kept.away) && (under || !!left);
    // A step has its focus and its height only once the page it leads to is drawn.
    if (last?.id === id || (step && !(view && (Part || why)) && !failed)) return;
    was.current = { id, part: entry.id, depth: book.depth };
    growing.current?.disconnect();
    delete kept.away;
    const title = () => (under ? panelIn(at).querySelector<HTMLElement>('h2[tabindex]') : last && at.querySelector<HTMLElement>('[role="tab"][aria-selected="true"]')) ?? at.querySelector<HTMLElement>('h1');
    if (step) {
      const main = at.querySelector('main')!;
      // The parts of Insights come one after the other: until the press is there and the page is as high as it was. The pilot who has gone on ends it.
      const grown = () => {
        const whole = () => !left || (main.scrollTop >= left.scroll - 1 && (!left.press || !!pressed(at, left.press)[left.nth]));
        if (whole()) return;
        let on = document.activeElement, high = main.scrollTop;
        growing.current = new MutationObserver((_, self) => {
          if (document.activeElement !== on || Math.abs(main.scrollTop - high) > 1) return self.disconnect();
          stand(left);
          [on, high] = [document.activeElement, main.scrollTop];
          if (whole()) self.disconnect();
        });
        growing.current.observe(panelIn(at), { childList: true, subtree: true });
      };
      const stand = (by: typeof left) => {
        ((by?.press && pressed(at, by.press)[by.nth]) || title())?.focus({ preventScroll: true });
        main.scrollTop = by?.scroll ?? 0;
      };
      stand(kept.reading ? undefined : left);
      if (!kept.reading) return grown();
      // The page is long enough only with what it reads. The pilot who has gone on meanwhile is not taken back.
      const on = document.activeElement;
      if (kept.reading && left) kept.ready = () => { if (main.scrollTop === 0 && document.activeElement === on) { stand(left); grown(); } };
      return;
    }
    // Come back after a reload, which leaves nothing of where the page was left: its top.
    if (last && book.depth < last.depth) at.querySelector('main')!.scrollTop = 0;
    if (last?.part !== entry.id && (document.activeElement ?? document.body) === document.body) title()?.focus();
  });
  // While a place has no page a press opens its tab.
  const down = (to: Sub) => {
    if (!isDown(placeIn(view, to))) return book.onSub({ tab: to.tab });
    asked.current = null;
    book.kept.left = leftAt(page.current!);
    book.down(to);
  };
  const openSet = (set: string, n: number) => { down({ tab: 'logbook', set }); asked.current = { set, n }; };
  // The page is there again as it was left once the debrief is closed.
  const open = (flight: string) => { Object.assign(book.kept, { left: leftAt(page.current!), away: true }); book.open(flight); };
  const plan = book.plan && ((from: string, to: string) => {
    Object.assign(book.kept, { left: leftAt(page.current!), away: true });
    book.plan!(from, to);
  });
  const tabs = <Tabs tabs={TABS} value={chosen} label={words.tabs} panel={PANEL} press="log.tab" onPick={(id) => book.onSub({ tab: id as Tab })} />, label = tabId(PANEL, chosen);
  const about = placeLine(told, 'logbook'), aboutLine = about && <p className="wl-app-shell__about" data-v="tips">{about}</p>;
  const head = <Head told={told} lost={lost} />;
  const fault = failed && unreadSay(words.unread, failed), unread = fault && (
    <div className="wl-page-logbook__group" data-v="log.unread">
      <Sentence tone="failed" icon="failed" second={fault.why}>{fault.says}</Sentence>
      <div><Button kind={view ? 'quiet' : 'filled'} press="log.again" disabled={lost} onPress={again}>{words.again}</Button></div>
    </div>
  );
  const without = why && missing(why), { onSub, beside, up, from, start, network, approaches, flightPage, moments, debrief, answerPage, answers, flightSet, seen, history } = book;
  const props = { view: view!, lost, place, actions, still, onSub, down, beside, up, from, sub, open, start, plan, network, approaches, flightPage, moments, debrief, answerPage, answers, flightSet, seen, history, asked: asked.current, again, change, code: sub.key };
  return (
    <div className="wl-root" ref={page}>
      <AppShell title={words.title} about={about} place={place} nav={nav} header={head}>
        <div className="wl-page-logbook__tabs">{tabs}</div>
        <div className="wl-page-logbook__part" id={PANEL} ref={panel} role="tabpanel" aria-labelledby={label}>
          {unread}
          {/* Until the flights are read every part says the same. */}
          {waiting && <div className="wl-page-logbook__group" data-v="log.waiting"><Sentence tone={waiting.rests ? 'plain' : 'working'} icon="logbook" work={!lost}>{waiting.says}</Sentence><p className="wl-page-logbook__quiet">{waiting.left}</p></div>}
          {view ? Part ? <WayContext.Provider value={openSet}><Safe part={`logbook.${entry.id}`} on={view} key={id}><Part {...props} /></Safe></WayContext.Provider> : without && <div className="wl-page-logbook__group">{without.sentence}<div>{without.press}</div></div> : !failed && <Waiting lost={lost} />}
        </div>
      </AppShell>
    </div>
  );
}

export default function LogbookPage(props: PageProps) {
  const book = useContext(BookContext);
  return book ? <Logbook {...props} book={book} /> : props.instead;
}
