import { useEffect, useRef } from 'react';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';

/** How long the mouse rests on the "i" before its tip opens (--delay-tip). */
export const TIP_DELAY = 500;

/** A hint line: one muted sentence on a step. Hidden while Show tips is off. */
export function Hint({ children, status }: { children: string; status?: boolean }) {
  return <p className="wp-hint" role={status ? 'status' : undefined}>{children}</p>;
}

/**
 * The faint "i" beside a control whose effect is not obvious (README rule 16). It opens on hover with a mouse after
 * 500 ms, on tap, and with Enter or Space; leaving closes a tip the mouse opened, and a click keeps it open.
 */
export function Tip({ id, about, children, align }: { id: string; about: string; children: string; align?: 'end' }) {
  const popups = usePopup();
  const open = popups.open === id;
  const wait = useRef<ReturnType<typeof setTimeout> | null>(null);
  const byHover = useRef(false);
  const stop = () => { if (wait.current) clearTimeout(wait.current); wait.current = null; };
  useEffect(() => stop, []);
  useEffect(() => { if (!open) byHover.current = false; }, [open]);
  return (
    <span className="wp-anchor wp-tip"
      onPointerEnter={(e) => {
        if (e.pointerType !== 'mouse' || open) return;
        stop();
        wait.current = setTimeout(() => { byHover.current = true; (popups.show ?? popups.toggle)(id); }, TIP_DELAY);
      }}
      onPointerLeave={(e) => {
        if (e.pointerType !== 'mouse') return;
        stop();
        if (byHover.current && open) popups.close();
      }}>
      <button type="button" className="wp-info-trigger wp-tip__trigger" aria-label={`About ${about}`} aria-controls={id} aria-expanded={open}
        onClick={() => {
          stop();
          // A click on a tip the mouse opened keeps it open.
          if (byHover.current && open) { byHover.current = false; return; }
          popups.toggle(id);
        }}>
        <Icon name="info" />
      </button>
      <span className="wp-popover wp-tip__body" id={id} role="tooltip" data-align={align} hidden={!open}>
        <span className="wp-popover__body">{children}</span>
      </span>
    </span>
  );
}
