// For the tests of what lies over the page: it stands beside the part's own place, and keys go to where the focus is.
import { act, window } from './ui.ts';

const { document } = window;
export const at = <T extends Element = HTMLElement>(selector: string): T => {
  const found = document.querySelector<T>(selector);
  if (!found) throw new Error(`no ${selector} in ${document.body.innerHTML}`);
  return found;
};
export const none = (selector: string) => !document.querySelector(selector);
export const all = (selector: string) => [...document.querySelectorAll<HTMLElement>(selector)];
export const focused = () => document.activeElement as HTMLElement;

/** Holds a key down; true when nobody kept it from doing what it does by itself. A button that is pressed by the key is pressed. */
export function key(name: string, more: { shiftKey?: boolean; ctrlKey?: boolean; repeat?: boolean } = {}): boolean {
  const on = focused(), event = new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true, ...more });
  let goes = true;
  act(() => { goes = on.dispatchEvent(event); });
  if (goes && (name === 'Enter' || name === ' ') && on.tagName === 'BUTTON') act(() => on.click());
  return goes;
}

/** Types into the field that has the focus. */
export function type(text: string) {
  const field = focused() as HTMLInputElement;
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, text);
    field.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

/** The window as wide as a phone, or not. */
export function phone(yes: boolean) {
  Object.assign(window, { matchMedia: () => ({ matches: yes, addEventListener() {}, removeEventListener() {} }) });
}

/** A stand-in for the browser's top layer, which jsdom has not. What was shown last is the last here. */
export function giveTopLayer(): { shown: HTMLElement[]; take: () => void } {
  const shown: HTMLElement[] = [], proto = window.HTMLElement.prototype as any;
  const out = (e: HTMLElement) => { const i = shown.indexOf(e); if (i >= 0) shown.splice(i, 1); };
  proto.showPopover = function (this: HTMLElement) {
    if (this.getAttribute('popover') === null || shown.includes(this)) throw new Error('not to be shown');
    shown.push(this);
    // jsdom's own styles hide a box with this attribute, and nothing that is hidden takes the focus.
    this.style.display = 'block';
  };
  proto.hidePopover = function (this: HTMLElement) { out(this); this.style.display = ''; };
  return { shown, take: () => { delete proto.showPopover; delete proto.hidePopover; } };
}
