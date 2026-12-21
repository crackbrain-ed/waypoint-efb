// Small popovers (tips, How measured, a gate, the ask queue, Dispatched, the profile's caps) are drawn in the browser's
// top layer: over every other layer of the page, and clipped by nothing. The box stays where it is in the page's tree,
// so focus, `inert` and the screen reader's order do not change. This file only shows, hides and places the box; it
// never writes what is in it.

/** Never nearer than this to the window's edge, in px. */
export const EDGE = 8;
/** Between the trigger and the box, as `--space-1` puts it in the anchor today. */
export const GAP = 4;

export interface Rect { top: number; left: number; right: number; bottom: number }
export interface Size { width: number; height: number }

/**
 * Where the box goes: under the trigger with left edges in line (`end`: right edges), or above when there is no room
 * below (`top` asks for above first). Kept at least EDGE px inside the window.
 */
export function place(trigger: Rect, box: Size, view: Size, align?: string | null, side?: string | null): { left: number; top: number } {
  const want = align === 'end' ? trigger.right - box.width : trigger.left;
  const left = Math.max(EDGE, Math.min(want, view.width - EDGE - box.width));
  const below = trigger.bottom + GAP;
  const above = trigger.top - GAP - box.height;
  const fitsBelow = below + box.height <= view.height - EDGE;
  const fitsAbove = above >= EDGE;
  let top: number;
  if (side === 'top') top = fitsAbove || (!fitsBelow && trigger.top > view.height - trigger.bottom) ? above : below;
  else top = fitsBelow || (!fitsAbove && view.height - trigger.bottom >= trigger.top) ? below : above;
  top = Math.max(EDGE, Math.min(top, view.height - EDGE - box.height));
  return { left: Math.round(left), top: Math.round(top) };
}

interface OnTop extends HTMLElement { showPopover(): void; hidePopover(): void }
const canShow = (box: HTMLElement): box is OnTop => typeof (box as Partial<OnTop>).showPopover === 'function';

/** The styles the helper sets on the box, taken off again when it closes. */
const SET = ['position', 'left', 'top', 'right', 'bottom', 'max-width', 'max-height', 'overflow'] as const;

export interface Shown {
  /** Places the box again from the trigger's rectangle, as after a render. */
  place(): void;
  /** Takes the box out of the top layer and gives it back to the page's own drawing. */
  hide(): void;
}

/**
 * Shows the box in the top layer under (or above) its trigger. A browser without `showPopover` keeps today's drawing:
 * nothing is changed and the box stays in its anchor. The box closes, by `onLeave`, when the page scrolls under the
 * trigger or the window changes width; it is never moved along. A change of height alone places it again.
 */
export function showOnTop(box: HTMLElement, trigger: Element, onLeave: () => void): Shown {
  const none: Shown = { place: () => {}, hide: () => {} };
  if (!canShow(box)) return none;
  box.setAttribute('popover', 'manual');
  try {
    box.showPopover();
  } catch {
    box.removeAttribute('popover');
    return none;
  }
  const win = box.ownerDocument.defaultView!;
  const doc = box.ownerDocument;
  const put = () => {
    const view = { width: doc.documentElement.clientWidth || win.innerWidth, height: doc.documentElement.clientHeight || win.innerHeight };
    const s = box.style;
    s.setProperty('position', 'fixed');
    s.setProperty('right', 'auto');
    s.setProperty('bottom', 'auto');
    s.setProperty('left', '0px');
    s.setProperty('top', '0px');
    s.removeProperty('max-width');
    s.removeProperty('max-height');
    s.removeProperty('overflow');
    let r = box.getBoundingClientRect();
    if (r.width > view.width - 2 * EDGE) {
      s.setProperty('max-width', `${view.width - 2 * EDGE}px`);
      r = box.getBoundingClientRect();
    }
    if (r.height > view.height - 2 * EDGE) {
      s.setProperty('max-height', `${view.height - 2 * EDGE}px`);
      s.setProperty('overflow', 'auto');
      r = box.getBoundingClientRect();
    }
    const at = place(trigger.getBoundingClientRect(), { width: r.width, height: r.height }, view, box.dataset.align, box.dataset.side);
    s.setProperty('left', `${at.left}px`);
    s.setProperty('top', `${at.top}px`);
  };
  // Only a scroll that moves the trigger counts; a list scrolling beside it, or the box's own list, does not.
  const scrolled = (event: Event) => {
    const t = event.target;
    if (t instanceof win.Node && t !== doc && (box.contains(t) || !t.contains(trigger))) return;
    onLeave();
  };
  // Only a new width closes it. A new height alone (a phone's address bar, the soft keyboard) places it again.
  const wide = win.innerWidth;
  const resized = () => { if (win.innerWidth !== wide) onLeave(); else put(); };
  doc.addEventListener('scroll', scrolled, { capture: true, passive: true });
  win.addEventListener('resize', resized);
  put();
  let gone = false;
  return {
    place: () => { if (!gone && box.isConnected) put(); },
    hide: () => {
      if (gone) return;
      gone = true;
      doc.removeEventListener('scroll', scrolled, { capture: true });
      win.removeEventListener('resize', resized);
      try { box.hidePopover(); } catch { /* already out of the top layer, or out of the page */ }
      box.removeAttribute('popover');
      for (const p of SET) box.style.removeProperty(p);
      if (!box.getAttribute('style')) box.removeAttribute('style');
    },
  };
}

/** The control that opened the box: the one that names it and is in sight, else the box's anchor. */
export function triggerOf(box: HTMLElement): Element | null {
  const named = [...box.ownerDocument.querySelectorAll('[aria-controls]')]
    .filter((e) => e.getAttribute('aria-controls') === box.id && !e.closest('[hidden]'));
  return named[0] ?? box.closest('.wp-anchor');
}
