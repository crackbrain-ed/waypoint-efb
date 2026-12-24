import { useEffect, useId, useRef, type ReactNode, type RefObject } from 'react';
import { flushSync } from 'react-dom';
import { usePhone } from '../lib/phone.ts';
import { BottomSheet } from './BottomSheet.tsx';
import { put } from './place.ts';
import { Scrim } from './Scrim.tsx';
import { over, useOverlay, type Overlay } from './useOverlay.ts';

export interface PopoverProps {
  /** What opened it. It stands beside that, and the focus goes back there. */
  anchor: RefObject<HTMLElement | null>;
  open: boolean;
  onClose: () => void;
  /** Its name. On a phone it stands over the content; with `heading` everywhere. */
  title: string;
  heading?: boolean;
  /** The word on the close button a phone has. */
  close: string;
  narrow?: boolean;
  /** The content is one list with its own name and keys: it scrolls by itself, and Tab closes it and goes on. */
  list?: boolean;
  /** At every width as on a phone. */
  sheet?: boolean;
  first?: Overlay['first'];
  children: ReactNode;
}

function Panel({ anchor, onClose, title, heading = false, narrow = false, list = false, first, children }: Omit<PopoverProps, 'open' | 'close' | 'sheet'>) {
  const box = useRef<HTMLDivElement>(null), scrim = useRef<HTMLDivElement>(null), id = useId(), latest = useRef(onClose);
  latest.current = onClose;
  const place = () => {
    if (anchor.current?.isConnected) put(box.current!, anchor.current);
  };
  useOverlay({ box, scrim, anchor, onClose, first, place, light: true, leaves: list });
  useEffect(() => {
    // It is not moved along: what moves its opener closes it. A new height alone, as of a keyboard, places it again.
    const wide = window.innerWidth, seen = window.visualViewport;
    const scrolled = (e: Event) => { if (e.target instanceof Node && !box.current!.contains(e.target) && e.target.contains(anchor.current)) latest.current(); };
    const resized = () => { if (window.innerWidth !== wide) latest.current(); else place(); };
    document.addEventListener('scroll', scrolled, true);
    window.addEventListener('resize', resized);
    seen?.addEventListener('resize', resized);
    return () => {
      document.removeEventListener('scroll', scrolled, true);
      window.removeEventListener('resize', resized);
      seen?.removeEventListener('resize', resized);
    };
  }, []);
  // A press beside it only closes it. On what opens another list it opens that one, so going from value to value takes one press each.
  const beside = (x: number, y: number) => {
    const from = anchor.current;
    flushSync(onClose);
    const other = document.elementFromPoint?.(x, y)?.closest<HTMLButtonElement>('button[aria-haspopup]');
    if (!other || other === from || other.disabled) return;
    other.focus({ preventScroll: true });
    other.click();
  };
  return over(
    <>
      <Scrim ref={scrim} onPress={beside} />
      <div className={['wl-popover', narrow && 'wl-popover--narrow', list && 'wl-popover--list'].filter(Boolean).join(' ')} ref={box} tabIndex={-1}
        {...(list ? {} : { role: 'dialog', 'aria-modal': true, ...(heading ? { 'aria-labelledby': id } : { 'aria-label': title }) })}>
        {heading && <h2 className="wl-popover__title" id={id}>{title}</h2>}
        {children}
      </div>
    </>,
  );
}

/** A panel beside what opened it; on a phone a sheet from the lower edge. */
export function Popover({ open, close, sheet = false, ...panel }: PopoverProps) {
  const phone = usePhone();
  if (!open) return null;
  if (!phone && !sheet) return <Panel {...panel} />;
  const { anchor, onClose, title, list, first, children } = panel;
  return <BottomSheet open light anchor={anchor} onClose={onClose} title={title} close={close} list={list} first={first}>{children}</BottomSheet>;
}
