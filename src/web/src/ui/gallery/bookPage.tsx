import type { ReactNode } from 'react';
import { Tabs, tabId } from '../form/Tabs.tsx';
import { AppShell } from '../shell/AppShell.tsx';
import { Header } from '../shell/Header.tsx';
import { clockInHead, moreInBar, moreInHead } from './more.tsx';
import { NavRail, type Place } from '../shell/NavRail.tsx';

/** The frame of the Logbook around one of its tabs, for the scenes of all of them. The data were worked out once: a test holds them to the page. */
export interface BookFrame {
  title: string;
  about?: string;
  places: Place[];
  header: { callsign?: string; from: string; to: string; meta: string; clock: string; old: boolean };
  tabs: { id: string; text: string }[];
  tabsLabel: string;
}
const PANEL = 'logbook-part';

export function BookPage({ frame: { title, about, places, header: { from, to, ...header }, tabs, tabsLabel }, tab, children }: { frame: BookFrame; tab: string; children: ReactNode }) {
  return (
    <div className="wl-root">
      <AppShell title={title} about={about} place="pc" nav={<NavRail places={places} value="logbook" onPick={() => {}} press="nav.place" label="Places" mark="wayPoint" more={moreInBar} />} header={<Header {...header} clockMore={clockInHead} more={moreInHead} route={<><b>{from}</b> to <b>{to}</b></>} />}>
        <div className="wl-page-logbook__tabs"><Tabs tabs={tabs} value={tab} label={tabsLabel} panel={PANEL} press="log.tab" onPick={() => {}} /></div>
        <div className="wl-page-logbook__part" id={PANEL} role="tabpanel" aria-labelledby={tabId(PANEL, tab)}>{children}</div>
      </AppShell>
    </div>
  );
}

/** Nothing in the page is wider than its place, and no two parts lie on each other. */
export function checkBook(): string[] {
  const main = document.querySelector('main')!, wrong: string[] = [], at = main.getBoundingClientRect(), edge = parseFloat(getComputedStyle(main).paddingRight);
  if (main.scrollWidth > main.clientWidth) wrong.push(`the page is ${main.scrollWidth - main.clientWidth} px wider than its place`);
  // A point at the end of a tape stands with its middle on it: half of it, 4 px, is in the edge of the page.
  for (const e of main.querySelectorAll('.wl-page-logbook__part *:not(svg *)')) {
    const box = e.getBoundingClientRect();
    if (box.width > 1 && !e.closest('.wl-said, table') && box.right > at.left + main.clientWidth - edge + (e.matches('.wl-form-tape__point') ? 4 : 0) + 1) wrong.push(`"${(e.textContent || e.className).slice(0, 40)}" ends ${Math.round(box.right - at.left - main.clientWidth + edge)} px outside the page`);
  }
  const parts = [...main.querySelectorAll('.wl-page-logbook__part > *')].map((e) => e.getBoundingClientRect());
  parts.forEach((b, i) => { if (i && b.top < parts[i - 1].bottom) wrong.push(`part ${i + 1} begins ${parts[i - 1].bottom - b.top} px inside the one before`); });
  return wrong;
}
