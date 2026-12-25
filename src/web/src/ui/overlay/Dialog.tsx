import { useId, useLayoutEffect, useRef, type MouseEvent, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { IN_A_BOX } from '../lib/soft.ts';
import { Scrim } from './Scrim.tsx';
import { over, useOverlay } from './useOverlay.ts';

export interface Answer {
  text: string;
  press: string;
  onPress: () => void;
  icon?: string;
  /** It leads out: the browser follows it and `onPress` only hears of it. Nothing in the tablet follows a link, so there it is a press. */
  href?: string;
  /** The one filled button. */
  main?: boolean;
  /** It ends, cancels or removes something. It is never the filled one. */
  danger?: boolean;
  /** It is on its way. */
  busy?: boolean;
  disabled?: boolean;
}

export interface DialogProps {
  title: string;
  children: ReactNode;
  /** The quiet one first. */
  actions: readonly Answer[];
  /** The quiet answer, for Escape and a press beside it. Left out where only a button may answer, as while an answer is on its way. */
  onClose?: () => void;
}

/** So long after it opened a finger does not give the dangerous answer: the second tap of two may land on it. In milliseconds. */
const ARMED = 500;

/** A question that must be answered. The page behind is dimmed and out of reach until it is. */
export function Dialog({ title, children, actions, onClose }: DialogProps) {
  if (actions.some((a) => a.main && a.danger)) throw new RangeError('dialog-danger-filled');
  if (actions.filter((a) => a.main).length > 1) throw new RangeError('dialog-two-filled');
  const box = useRef<HTMLDivElement>(null), scrim = useRef<HTMLDivElement>(null), heading = useRef<HTMLHeadingElement>(null), id = useId();
  const opened = useRef(0);
  useLayoutEffect(() => { opened.current = performance.now(); }, []);
  // A key has no count and must have reached the button first.
  const early = (e: MouseEvent) => {
    const at = (e.target as Element).closest<HTMLElement>('[data-press]')?.dataset.press;
    if (e.detail === 0 || !actions.some((a) => a.danger && a.press === at) || (e.detail === 1 && performance.now() - opened.current >= ARMED)) return;
    e.preventDefault();
    e.stopPropagation();
  };
  // The question is read first, and no Enter that was meant for the page gives an answer.
  useOverlay({ box, scrim, onClose, first: () => heading.current });
  return over(
    <>
      <Scrim ref={scrim} dim onPress={onClose} />
      <div className="wl-dialog" style={IN_A_BOX} ref={box} role="dialog" aria-modal="true" aria-labelledby={`${id}t`} aria-describedby={`${id}d`} tabIndex={-1}>
        <h2 className="wl-dialog__title" id={`${id}t`} ref={heading} tabIndex={-1}>{title}</h2>
        <div className="wl-dialog__text" id={`${id}d`}>{children}</div>
        <div className="wl-dialog__actions" onClickCapture={early}>
          {actions.map((a) => (a.href && !a.disabled && !__TABLET__ ? /^https:\/\//i.test(a.href) && (
            // The same element while its words change: the browser is still following it.
            <a key={a.press} className={a.main ? 'wl-button' : 'wl-button wl-button--quiet'} href={a.href} target="_blank" rel="noreferrer" data-press={a.press} onClick={a.onPress}>{a.icon && <Icon name={a.icon} size={18} />}{a.text}</a>
          ) : (
            <Button key={a.press + a.text} kind={a.main ? 'filled' : 'quiet'} icon={a.icon} press={a.press} busy={a.busy} disabled={a.disabled} onPress={a.onPress}>{a.text}</Button>
          )))}
        </div>
      </div>
    </>,
  );
}
