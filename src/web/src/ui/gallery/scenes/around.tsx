import { createElement, useRef, useState, type ReactNode } from 'react';
import { Button } from '../../base/Button.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { Popover } from '../../overlay/Popover.tsx';
import { Toast } from '../../overlay/Toast.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header } from '../../shell/Header.tsx';
import { NavRail } from '../../shell/NavRail.tsx';
import page from '../../../../../../design-system/line/scenes/around.json';
import tablet from '../../../../../../design-system/line/scenes/around-tablet.json';
import { inWindow, Opens } from '../Opens.tsx';

/**
 * What lies over every page: "More" with its lists, the two questions about a flight, the report, a message, and the tablet's question.
 * The words inside are the page's own markup, kept by pages/around/Dialogs.test.ts and aroundTablet.test.ts; the frames are drawn here.
 */
type Tree = string | [tag: string, attributes: Record<string, string>, children: Tree[]];
interface Shown {
  kind: string;
  title: string;
  icon?: string;
  second?: string;
  inside: Tree[];
  answers?: { text: string; press: string; icon?: string; main?: boolean; disabled?: boolean; leads?: boolean }[];
}
const all = { ...page, ...tablet } as unknown as Record<string, Shown>;
export const views = ['closed', ...Object.keys(all)];
export const sizes: [number, number][] = [[360, 780]];
export const kept: [number, number][] = [[390, 844], [800, 1280], [1280, 800]];

const props: Record<string, string> = { 'xlink:href': 'xlinkHref', class: 'className', for: 'htmlFor', viewbox: 'viewBox', tabindex: 'tabIndex', maxlength: 'maxLength', readonly: 'readOnly', autocomplete: 'autoComplete', enterkeyhint: 'enterKeyHint', autocapitalize: 'autoCapitalize', spellcheck: 'spellCheck', value: 'defaultValue' };
const draw = (tree: Tree, key: number): ReactNode => (typeof tree === 'string' ? tree
  : createElement(tree[0], { key, ...Object.fromEntries(Object.entries(tree[1]).map(([name, value]) => [props[name] ?? name, name === 'disabled' || name === 'readonly' ? true : name === 'tabindex' ? Number(value) : value])) }, ...tree[2].map(draw)));

const places = [{ id: 'fly', icon: 'flight', name: 'Fly' }, { id: 'flows', icon: 'flows', name: 'Flows' }, { id: 'logbook', icon: 'logbook', name: 'Logbook' }, { id: 'settings', icon: 'settings', name: 'Settings' }];

export default function Scene({ view = 'closed' }: { view?: string }) {
  const shown = view === 'closed' ? null : all[view], [open, setOpen] = useState(false), opener = useRef<HTMLElement>(null), none = () => {};
  return (
    <Opens now={shown?.kind === 'panel'} press=".wl-header__more button"><div className="wl-root">
      <AppShell title="Cruise" place="pc"
        nav={<NavRail places={places} value="fly" onPick={none} press="nav.place" label="Places" mark="wayPoint" more={{ text: 'More', press: 'more.open', onPress: none, open, count: view === 'before' || view === 'closed' ? { n: 2, words: 'more for you' } : undefined }} />}
        header={<Header callsign="WWW88WW" route={<><b>XEXA</b> to <b>XEXB</b></>} meta="Example flight, XTWN" clock="10:24Z" more={<span ref={(e) => { opener.current = e?.querySelector('button') ?? null; }}><Button kind="quiet" press="more.open" onPress={() => setOpen(true)}>More{(view === 'before' || view === 'closed') && <> <span className="wl-page-around__count">2<span className="wl-said"> more for you</span></span></>}</Button></span>} />}
        stage={{ line: null }} />
      {shown?.kind === 'panel' && <Popover anchor={opener} open={open} onClose={() => setOpen(false)} title={shown.title} heading close="Close">{shown.inside.map(draw)}</Popover>}
      {shown?.kind === 'dialog' && <Dialog title={shown.title} actions={shown.answers!.map(({ leads, ...a }) => ({ ...a, href: leads ? 'https://example.test/' : undefined, onPress: none }))}>{shown.inside.map(draw)}</Dialog>}
      <Toast text={shown?.kind === 'toast' ? shown.title : null} icon={shown?.icon} second={shown?.second} close="Dismiss" onDismiss={none} seconds={3600} />
    </div></Opens>
  );
}

export function check(view = 'closed'): string[] {
  if (view === 'closed') return [];
  const kind = all[view].kind, wrong = inWindow(kind === 'panel' ? (innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover') : kind === 'dialog' ? '.wl-dialog' : '.wl-toast');
  // A message lies on no place of the bar.
  const bar = document.querySelector('.wl-nav-rail')!.getBoundingClientRect(), message = document.querySelector('.wl-toast')?.getBoundingClientRect();
  if (innerWidth <= 700 && message && message.bottom > bar.top) wrong.push('the message lies on the places');
  // The whole callsign and route, at 360 wide too.
  const whole = document.querySelector('.wl-page-around__whole');
  if (view === 'more' && !whole) wrong.push('the callsign is not there');
  const panel = document.querySelector('.wl-popover')?.getBoundingClientRect(), opener = document.querySelector('.wl-header__more button')!.getBoundingClientRect();
  if (view === 'counting' && panel && innerHeight >= 1000 && panel.top - opener.bottom > 8) wrong.push('the panel stands off its button');
  if (whole && whole.scrollWidth > whole.clientWidth) wrong.push('the callsign is cut');
  for (const answer of document.querySelectorAll('.wl-dialog__actions > *, .wl-menu__item')) if (answer.getBoundingClientRect().height < 43.5) wrong.push(`"${answer.textContent}" is too low for a finger`);
  return wrong;
}
