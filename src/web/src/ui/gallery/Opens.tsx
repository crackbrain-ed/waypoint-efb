import { useEffect, type ReactNode } from 'react';

/** Presses the first button in it, or the one that `press` finds, as a pilot does, and again when a window of another width has closed what it opened. With `typed` that is typed there and taken with Enter. */
export function Opens({ now = true, press = 'button', typed, children }: { now?: boolean; press?: string; typed?: string; children: ReactNode }) {
  useEffect(() => {
    if (!now) return;
    const open = () => {
      if (document.querySelector('body > .wl-root [role="dialog"], .wl-popover')) return;
      const button = document.querySelector<HTMLElement>(`.g-opens ${press}`);
      button?.focus();
      button?.click();
      if (typed) setTimeout(write, 0);
    };
    const write = () => {
      const field = document.querySelector<HTMLInputElement>('body > .wl-root input')!;
      Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!.call(field, typed);
      field.dispatchEvent(new Event('input', { bubbles: true }));
      setTimeout(() => field.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true })), 0);
    };
    // The panel closes in a moment: looked for until then, so that it is open again in the next picture.
    const soon = () => { for (let ms = 0; ms < 30; ms += 2) setTimeout(open, ms); };
    // The line has its buttons once it knows its room.
    if (document.querySelector(`.g-opens ${press}`)) open(); else soon();
    window.addEventListener('resize', soon);
    return () => window.removeEventListener('resize', soon);
  }, []);
  return <div className="g-opens">{children}</div>;
}

/** What must hold for every panel: it is inside the window, on top at each of its corners, and says all of its words. */
export function inWindow(selector: string): string[] {
  const box = document.querySelector(selector), wrong: string[] = [];
  if (!box) return [`no ${selector}`];
  const { left, top, right, bottom } = box.getBoundingClientRect(), wide = document.documentElement.clientWidth, high = document.documentElement.clientHeight;
  if (left < -0.5 || top < -0.5 || right > wide + 0.5 || bottom > high + 0.5) wrong.push(`${selector} leaves the window: ${[left, top, right, bottom].map(Math.round)}`);
  for (const [x, y] of [[left + 12, top + 12], [right - 12, top + 12], [left + 12, bottom - 12], [right - 12, bottom - 12]]) if (!box.contains(document.elementFromPoint(x, y))) wrong.push(`something lies over ${selector} at ${Math.round(x)}, ${Math.round(y)}`);
  if (box.scrollWidth > box.clientWidth) wrong.push(`${selector} is wider than it shows`);
  return wrong;
}
