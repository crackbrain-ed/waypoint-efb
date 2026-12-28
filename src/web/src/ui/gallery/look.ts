// What scripts/gallery.mjs measures in a drawn scene, at every size.
import { aircraftSeen } from './readable.ts';
import { isPage, type Scene } from './scene.ts';

const HIT = 44;
/** What can be pressed or typed into. */
const CONTROLS = ['button', 'a[href]', 'input:not([type="hidden"])', 'select', 'textarea', ...['button', 'link', 'switch', 'checkbox', 'radio', 'tab', 'option', 'menuitem', 'slider', 'spinbutton', 'textbox', 'searchbox', 'combobox'].map((role) => `[role="${role}"]`)];
/** Drawn small, beside a name or as the name in a row, with a press area of 44 px over it (design-system/line/theme-rules.json, "reach"); and what gives way a little under a press (scenes/Reached.tsx). */
const SMALL = '.wl-choice--small, .wl-more-list__press, .wl-door, .wl-value__label--press, [data-g-held="pressed"] *';

/** The scene, and what lies over it: that is drawn at the end of the page. */
const DRAWN = ':is(.g-scene, body > .wl-root)';

const later: (() => string[])[] = [];
/** Is asked at every size once all pictures of the page are taken: a check that draws the page anew, which starts its movements again. */
export const afterPictures = (check: () => string[]) => { later.push(check); };
/** What was put off until then; or only whether there is any. */
export const after = (any = false): string[] | boolean => (any ? later.length > 0 : later.flatMap((check) => check()));

/** A sentence for each thing that is wrong with the scene in a window of this size. */
export function look(name: string, scene: Scene, view: string | undefined, width: number, height: number): string[] {
  const root = document.documentElement, all = <T extends Element>(selector: string) => [...document.querySelectorAll<T>(selector)];
  const wrong: string[] = [];
  later.length = 0;
  if (!document.querySelector('.g-scene')?.firstElementChild) wrong.push('nothing is drawn');
  if (root.scrollHeight > height) wrong.push(`the page is ${root.scrollHeight} px high in a window of ${height}`);
  if (root.scrollWidth > width) wrong.push(`the page is ${root.scrollWidth} px wide in a window of ${width}`);
  for (const control of all<HTMLElement>(`${DRAWN} :is(${CONTROLS.join(', ')})`)) {
    const { width: w, height: h } = control.getBoundingClientRect();
    if (control.checkVisibility() && !control.closest(SMALL) && (w < HIT - 0.5 || h < HIT - 0.5)) wrong.push(`"${control.textContent || control.getAttribute('aria-label') || control.tagName.toLowerCase()}" is ${Math.round(w)} by ${Math.round(h)} px to press`);
  }
  const filled = all(`${DRAWN} .wl-button:not(.wl-button--quiet, .wl-button--link)`).length;
  if (isPage(name) && filled > 1) wrong.push(`${filled} filled buttons on one page`);
  for (const use of all(`${DRAWN} use`)) {
    const at = use.getAttribute('href') ?? '';
    if (!document.getElementById(at.slice(1))) wrong.push(`the sign ${at} is not there`);
    if (at.startsWith('#wl-') && use.getAttribute('xlink:href') !== at) wrong.push(`the sign ${at} has no xlink:href for the tablet`);
  }
  return [...wrong, ...aircraftSeen(), ...(scene.check?.(view) ?? [])];
}
