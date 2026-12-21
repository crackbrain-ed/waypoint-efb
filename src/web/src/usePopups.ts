// The behaviour design-system/screens/screens.js gives the static frames, on React state: one popover or menu
// at a time, one modal at a time, focus return and Esc. That script can't be loaded here: it changes React's tree.
import { createContext, useContext, useEffect, useLayoutEffect, useRef, useState, type RefObject } from 'react';
import { showOnTop, triggerOf, type Shown } from './topLayer.ts';

export interface Popups {
  open: string | null;
  toggle(id: string): void;
  close(): void;
  /** Opens it, or keeps it open: a tip the mouse rests on. */
  show?(id: string): void;
}
export const PopupsContext = createContext<Popups>({ open: null, toggle: () => {}, close: () => {} });
export const usePopup = () => useContext(PopupsContext);

export type SheetId = 'record' | 'tools' | 'account' | 'apps' | 'swap';

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), [tabindex]:not([tabindex="-1"])';

export function usePopups(app: RefObject<HTMLDivElement | null>, asking: boolean, countingDown: boolean, probe: { pinned: boolean; hide(): void }) {
  const [open, setOpen] = useState<string | null>(null);
  const [sheet, setSheet] = useState<SheetId | null>(null);
  const opener = useRef<HTMLElement | null>(null);
  const returnTo = useRef<HTMLElement | null>(null);

  const popups: Popups = {
    open,
    toggle: (id) => setOpen((now) => (now === id ? null : id)),
    close: () => setOpen(null),
    show: (id) => setOpen(id),
  };
  const openSheet = (id: SheetId, from: HTMLElement) => {
    opener.current = from;
    setOpen(null);
    setSheet(id);
  };
  const closeSheet = () => {
    returnTo.current = opener.current;
    setOpen(null);
    setSheet(null);
  };

  /** Where the focus goes once the next render has taken `inert` off, as when a dialog closes. */
  const returnFocus = (to: HTMLElement | null) => { returnTo.current = to; };

  // The question must be answered: it takes the place of whatever was open.
  const clear = () => {
    setOpen(null);
    setSheet(null);
    returnTo.current = null;
  };
  useLayoutEffect(() => {
    if (asking) clear();
  }, [asking]);
  // Apart from the question: a sheet opened during a countdown stays, and a question that then arises still closes it.
  useLayoutEffect(() => {
    if (countingDown) clear();
  }, [countingDown]);

  // Everything beside the open modal is inert. Checked after every render, as the banner comes and goes.
  useLayoutEffect(() => {
    const root = app.current;
    if (!root) return;
    const modal = root.querySelector(':scope > [data-open]');
    for (const child of root.children) {
      const free = !modal || child === modal || child.matches('.wp-app__scrim, .wp-dialog-backdrop, .wp-toast-viewport');
      child.toggleAttribute('inert', !free);
    }
    returnTo.current?.focus();
    returnTo.current = null;
  });

  // The open popover is drawn in the top layer, over everything and clipped by nothing (topLayer.ts). After every
  // render: a box drawn anew is shown anew, and one still open is placed again from its trigger. Menus stay as they are.
  const onTop = useRef<{ box: HTMLElement; shown: Shown } | null>(null);
  useLayoutEffect(() => {
    const found = open ? app.current?.ownerDocument.getElementById(open) : null;
    const box = found && !found.hidden && found.matches('.wp-popover') ? found : null;
    if (onTop.current && onTop.current.box !== box) {
      onTop.current.shown.hide();
      onTop.current = null;
    }
    if (!box) return;
    if (onTop.current) { onTop.current.shown.place(); return; }
    const trigger = triggerOf(box);
    if (trigger) onTop.current = { box, shown: showOnTop(box, trigger, () => setOpen(null)) };
  });
  useEffect(() => () => { onTop.current?.shown.hide(); onTop.current = null; }, []);

  useLayoutEffect(() => {
    if (sheet) app.current?.querySelector<HTMLElement>(':scope > [data-open] h2')?.focus();
  }, [sheet]);

  const latest = useRef({ open, sheet, probe, closeSheet });
  latest.current = { open, sheet, probe, closeSheet };

  useEffect(() => {
    const doc = app.current!.ownerDocument;
    const click = (event: Event) => {
      const target = event.target as Element;
      const { open, probe } = latest.current;
      if (probe.pinned && !target.closest('.wp-profile__svg')) probe.hide();
      // A click on a trigger is the trigger's own business; one outside closes without moving focus.
      if (open && !target.closest('[aria-controls][aria-expanded]') && !doc.getElementById(open)?.contains(target)) setOpen(null);
    };
    const key = (event: KeyboardEvent) => {
      const { open, sheet, probe, closeSheet } = latest.current;
      const modal = app.current?.querySelector(':scope > [data-open]');
      if (event.key === 'Escape') {
        if (probe.pinned) probe.hide();
        else if (open && doc.getElementById(open)) {
          // Opened from a menu that has closed since, the focus goes back to the menu's own button.
          const from = [...doc.querySelectorAll<HTMLElement>(`[aria-controls="${open}"]`)].find((item) => !item.closest('[hidden]'))
            ?? doc.getElementById(open)!.closest('.wp-anchor')?.querySelector<HTMLElement>('[aria-controls]');
          setOpen(null);
          from?.focus();
        } else if (sheet) {
          event.preventDefault();
          closeSheet();
        }
        return;
      }
      if (event.key !== 'Tab' || !modal) return;
      const items = [...modal.querySelectorAll<HTMLElement>(FOCUSABLE)].filter((item) => !item.closest('[hidden]'));
      if (items.length === 0) return;
      const [first, last] = [items[0], items.at(-1)!];
      const active = doc.activeElement;
      if (!modal.contains(active) || !items.includes(active as HTMLElement)) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
      } else if (active === (event.shiftKey ? first : last)) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
      }
    };
    doc.addEventListener('click', click);
    doc.addEventListener('keydown', key);
    return () => {
      doc.removeEventListener('click', click);
      doc.removeEventListener('keydown', key);
    };
  }, [app]);

  return { popups, sheet, openSheet, closeSheet, returnFocus };
}
