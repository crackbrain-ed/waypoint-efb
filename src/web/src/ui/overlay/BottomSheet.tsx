import { useEffect, useId, useRef, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { putSheet } from './place.ts';
import { Scrim } from './Scrim.tsx';
import { over, useOverlay, type Overlay } from './useOverlay.ts';

export interface BottomSheetProps extends Pick<Overlay, 'anchor' | 'first' | 'light'> {
  open: boolean;
  onClose: () => void;
  title: string;
  /** The word on its close button. */
  close: string;
  /** The content is a list that scrolls by itself, under what stands over it. */
  list?: boolean;
  children: ReactNode;
}

function Sheet({ onClose, title, close, list = false, children, anchor, first, light }: Omit<BottomSheetProps, 'open'>) {
  const box = useRef<HTMLDivElement>(null), scrim = useRef<HTMLDivElement>(null), id = useId();
  const place = () => putSheet(box.current!, scrim.current!);
  useOverlay({ box, scrim, onClose, light, anchor, first, place });
  useEffect(() => {
    // A phone's keyboard comes up after the sheet.
    const seen = window.visualViewport;
    window.addEventListener('resize', place);
    seen?.addEventListener('resize', place);
    return () => {
      window.removeEventListener('resize', place);
      seen?.removeEventListener('resize', place);
    };
  }, []);
  return over(
    <>
      <Scrim ref={scrim} dim onPress={onClose} />
      <div className={`wl-bottom-sheet${list ? ' wl-bottom-sheet--list' : ''}`} ref={box} role="dialog" aria-modal="true" aria-labelledby={id} tabIndex={-1}>
        <div className="wl-bottom-sheet__head">
          <h2 className="wl-bottom-sheet__title" id={id}>{title}</h2>
          <Button kind="link" press="overlay.close" onPress={onClose}>{close}</Button>
        </div>
        {children}
      </div>
    </>,
  );
}

/** A panel from the lower edge, for a phone. The page behind is dimmed and out of reach. */
export function BottomSheet({ open, ...sheet }: BottomSheetProps) {
  return open ? <Sheet {...sheet} /> : null;
}
