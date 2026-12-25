// What lies over the page, as the page itself draws it, for the gallery's scenes: the words of each panel and dialog and its answers.
// The scene draws the frame with the same parts of ui/; what is inside is this copy of the page's own markup.
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { act, document, media, window, type Page } from './dom.ts';
import { openLine, tick } from './line.ts';
import { load } from './snapshots.ts';

type Tree = string | [tag: string, attributes: Record<string, string>, children: Tree[]];
export interface Shown {
  kind: 'panel' | 'dialog' | 'toast';
  title: string;
  icon?: string;
  second?: string;
  inside: Tree[];
  answers?: { text: string; press: string; icon?: string; main?: boolean; danger?: boolean; disabled?: boolean; leads?: boolean }[];
}

const iconOf = (e: Element) => e.querySelector('use')?.getAttribute('href')?.replace('#wl-i-', '');
function inside(of: Element): Tree[] {
  // Ids are given in the order the page made its parts, which is no matter here.
  const ids = new Map<string, string>(), id = (was: string) => { if (!ids.has(was)) ids.set(was, `i${ids.size}`); return ids.get(was)!; };
  const tree = (n: Node): Tree[] => {
    if (n.nodeType === 3) return n.textContent ? [n.textContent] : [];
    if (n.nodeType !== 1) return [];
    const e = n as HTMLInputElement, at: Record<string, string> = {};
    for (const { name, value } of e.attributes) if (!['style', 'value'].includes(name)) at[name] = ['id', 'for', 'name', 'aria-labelledby', 'aria-describedby'].includes(name) ? id(value)
      // Where a link leads is no matter for a picture, and no address stands in the design's files.
      : name === 'href' && !value.startsWith('#') ? '#' : value;
    if (/^(INPUT|TEXTAREA)$/.test(e.tagName)) return [[e.tagName.toLowerCase(), { ...at, value: e.value }, []]];
    return [[e.tagName.toLowerCase(), at, [...e.childNodes].flatMap(tree)]];
  };
  return [...of.childNodes].flatMap(tree);
}

export function shownNow(): Shown {
  const toast = document.querySelector('.wl-toast'), dialog = document.querySelector('.wl-dialog'), panel = document.querySelector('.wl-popover');
  if (dialog) {
    const answers = [...dialog.querySelectorAll<HTMLButtonElement>('.wl-dialog__actions > *')].map((e) => ({
      text: e.textContent!, press: e.dataset.press!, icon: iconOf(e), main: !e.classList.contains('wl-button--quiet') || undefined, disabled: e.disabled || undefined, leads: e.tagName === 'A' || undefined,
    }));
    return { kind: 'dialog', title: dialog.querySelector('h2')!.textContent!, inside: inside(dialog.querySelector('.wl-dialog__text')!), answers };
  }
  if (toast) {
    const second = toast.querySelector('.wl-toast__second')?.textContent ?? undefined, text = toast.querySelector('.wl-toast__text')!.textContent!;
    return { kind: 'toast', title: second ? text.slice(0, -second.length - 1) : text, icon: iconOf(toast.querySelector(':scope > .wl-icon') ?? document.createElement('i')), second, inside: [] };
  }
  assert.ok(panel, 'something is open');
  const copy = panel.cloneNode(true) as Element, title = copy.querySelector('.wl-popover__title')!;
  title.remove();
  // A copy keeps no text that was typed; a panel has no field.
  return { kind: 'panel', title: title.textContent!, inside: inside(copy) };
}

/** As wide as a callsign can be: the longest there is, in the widest letters. */
export const WIDEST = 'WWW88WW';
export const wide = () => { const s = load('vatsim-cruise'); s.flight!.plan!.callsign = WIDEST; return s; };
/** The service of the real flights did not accept the saved key. */
export const refusedKey = () => { const s = load('twin-taxi-out'); s.flight!.twin = { ...load('twin-cant-tell').flight!.twin!, why: 'badKey' }; return s; };
const pressIn = (press: string) => act(() => document.querySelector<HTMLElement>(`:is(.wl-popover, .wl-dialog, .wl-bottom-sheet) [data-press="${press}"]`)!.click());
export const openMore = (page: Page) => page.click(page.find(media.phone ? '.wl-nav-rail__more' : '.wl-header [data-press="more.open"]'));
export const pressThere = pressIn;

/** Writes the file, or holds it to what the page draws. */
export function hold(name: string, now: Record<string, Shown>) {
  const at = new URL(`../../../../design-system/line/scenes/${name}.json`, import.meta.url), text = `${JSON.stringify(now, null, 1)}\n`;
  if (process.env.UPDATE_SCENES) writeFileSync(at, text);
  assert.deepEqual(JSON.parse(readFileSync(at, 'utf8')), JSON.parse(text), 'write it anew with UPDATE_SCENES=1, then renew the pictures (npm run test:gallery)');
}
export { load, openLine, tick };
export const focused = () => document.activeElement as HTMLElement;
/** A key goes to where the focus is, and presses a button there as the browser does. */
export function key(name: string) {
  const on = focused(), event = new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true });
  let goes = true;
  act(() => { goes = on.dispatchEvent(event); });
  if (goes && name === 'Enter' && on.tagName === 'BUTTON') act(() => on.click());
}

/** The press in Settings that opens the report. */
export async function reportPress(page: Page, name = 'Report a problem') {
  const button = () => page.all<HTMLButtonElement>('[data-press="report.open"]').find((b) => b.textContent === name);
  for (let i = 0; i < 1000 && !button(); i++) await tick();
  return button()!;
}
