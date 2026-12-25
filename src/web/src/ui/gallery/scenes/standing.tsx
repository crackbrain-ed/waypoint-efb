import { useRef, useState } from 'react';
import { Popover } from '../../overlay/Popover.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Banner, type BannerProps } from '../../shell/Banner.tsx';
import { Header } from '../../shell/Header.tsx';
import { NavRail } from '../../shell/NavRail.tsx';
import page from '../../../../../../design-system/line/scenes/standing.json';
import { moreInBar, moreInHead } from '../more.tsx';
import { inWindow, Opens } from '../Opens.tsx';
import { draw, places, type Shown } from '../tree.tsx';

/** The one line over the head of every page about wayPoint itself, the others behind it, and the list of the clock. The page's own markup, kept by pages/around/standingScenes.test.ts. */
interface View { banner: (Omit<BannerProps, 'actions'> & { actions: { text: string; press: string; href?: string; opens?: boolean }[] }) | null; clock: string; old?: boolean; opens?: string; panel?: Shown }
const all = page as unknown as Record<string, View>;
export const views = Object.keys(all);
export const sizes: [number, number][] = [[360, 780], [700, 450]];
export const kept: [number, number][] = [[390, 844], [800, 1280], [1280, 800]];

export default function Scene({ view = 'lost' }: { view?: string }) {
  const { banner, clock, old, opens, panel } = all[view], [open, setOpen] = useState(false), opener = useRef<HTMLElement>(null);
  const show = (from: HTMLElement | null) => { opener.current = from; setOpen(true); };
  return (
    <Opens now={!!opens} press={`[data-press="${opens}"]`}><div className="wl-root">
      <AppShell title="Fly" place="pc" nav={<NavRail places={places} value="fly" onPick={() => {}} press="nav.place" label="Places" mark="wayPoint" more={moreInBar} />}
        banner={banner && <Banner {...banner} actions={banner.actions.map(({ href, opens: opening, ...a }) => ({ ...a, href: href && 'https://example.test/', opens: opening && open && opens === a.press, onPress: (from) => { if (a.press === opens) show(from); } }))} />}
        header={<Header callsign="WWW88WW" route={<><b>XEXA</b> to <b>XEXB</b></>} meta="Example flight, XTWN" clock={clock} old={old} clockMore={{ press: 'head.time', name: 'your time', open: open && opens === 'head.time', onPress: show }} more={moreInHead} />}
        stage={{ line: null }} />
      {panel && <Popover anchor={opener} open={open} onClose={() => setOpen(false)} title={panel.title} heading close="Close" narrow={opens === 'head.time'}>{panel.inside.map(draw)}</Popover>}
    </div></Opens>
  );
}

/** One line, whole, over the head; the clock is a button in line with the page; what opens is inside the window. */
export function check(view = 'lost'): string[] {
  const wrong: string[] = [], banner = document.querySelector<HTMLElement>('.wl-app-shell .wl-banner'), text = banner?.querySelector<HTMLElement>('.wl-banner__text');
  if (document.querySelectorAll('.wl-app-shell .wl-banner').length !== (all[view].banner ? 1 : 0)) wrong.push('there is more than one line');
  if (banner && text) {
    if (banner.scrollWidth > innerWidth || text.clientWidth < 200) wrong.push(`the line has ${text.clientWidth} px for its words`);
    if (banner.getBoundingClientRect().bottom > document.querySelector('.wl-header')!.getBoundingClientRect().top + 0.5) wrong.push('the line lies on the head');
    for (const action of banner.querySelectorAll('.wl-banner__actions > *')) if (action.getBoundingClientRect().right > innerWidth) wrong.push(`"${action.textContent}" leaves the window`);
  }
  const clock = document.querySelector('.wl-header__clock')!.getBoundingClientRect(), id = document.querySelector<HTMLElement>('.wl-header__id')!;
  if (clock.right > innerWidth || clock.width < 43.5) wrong.push('the clock');
  if (id.scrollWidth > id.clientWidth + 1 && innerWidth >= 390) wrong.push('the callsign is cut');
  if (all[view].panel) wrong.push(...inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover'));
  return wrong;
}
