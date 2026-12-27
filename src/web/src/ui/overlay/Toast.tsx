import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { onTop } from './layer.ts';
import { over } from './useOverlay.ts';

export interface ToastProps {
  /** Null: there is none. Keep the part itself in the page, so that a new message is read out. */
  text: string | null;
  icon?: string;
  /** What to do about it. */
  second?: string;
  action?: { text: string; press: string; onPress: () => void };
  /** The name of its close button. */
  close: string;
  onDismiss: () => void;
  /** A text to read: it stays twice as long. */
  lasting?: boolean;
  /** How long it stays. */
  seconds?: number;
}

/** A short message that goes by itself. It waits while the focus or a finger is on it, and lies over whatever is open. */
export function Toast({ text, icon, second, action, close, onDismiss, lasting, seconds = lasting ? 8 : 4 }: ToastProps) {
  const box = useRef<HTMLDivElement>(null), [held, setHeld] = useState(false), latest = useRef(onDismiss), there = text !== null;
  latest.current = onDismiss;
  useLayoutEffect(() => { if (there) return onTop(box.current!, true); setHeld(false); }, [there]);
  useEffect(() => {
    if (!there || held) return;
    const timer = setTimeout(() => latest.current(), seconds * 1000);
    return () => clearTimeout(timer);
  }, [there, text, second, held, seconds]);
  return over(
    <div data-message="" role="status">
      {there && (
        <div className="wl-toast" ref={box} onFocus={() => setHeld(true)} onBlur={() => setHeld(false)} onPointerEnter={() => setHeld(true)} onPointerDown={() => setHeld(true)} onPointerLeave={() => setHeld(false)}>
          {icon && <Icon name={icon} />}
          <span className="wl-toast__text">{text}{second && <> <span className="wl-toast__second">{second}</span></>}</span>
          {action && <Button kind="link" press={action.press} onPress={action.onPress}>{action.text}</Button>}
          <button type="button" className="wl-toast__close" data-press="overlay.close" aria-label={close} onClick={onDismiss}><Icon name="x" /></button>
        </div>
      )}
    </div>,
  );
}
