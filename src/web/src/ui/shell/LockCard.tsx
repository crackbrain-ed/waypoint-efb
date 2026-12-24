import { useEffect, useId, useLayoutEffect, useRef } from 'react';
import { Button } from '../base/Button.tsx';
import { coverRest } from './cover.ts';
import { Header } from './Header.tsx';
import { Mark, NavRail, type Place } from './NavRail.tsx';

export interface LockCardProps {
  title: string;
  /** The name of the field, and the words on the button. */
  label: string;
  unlock: string;
  onUnlock: (pin: string) => void;
  press: string;
  /** A wrong PIN, or how long to wait. */
  message?: string;
  /** Too many tries: no other one until the wait is over. */
  waiting?: boolean;
  /** The PIN is on its way. */
  busy?: boolean;
  /** The places as the page has them. None can be pressed. `label` and `mark` are read out. */
  nav: { places: Place[]; label: string; mark: string };
  /** The time, and whether it is an old one. */
  clock?: string;
  old?: boolean;
  /** How much waits for the pilot, and nothing of what it is. */
  note?: string;
}

/** The lock over the whole page. The rest of the page can't be reached while it is there. The PIN stands in the field only: not in the state, not in an attribute. */
export function LockCard({ title, label, unlock, onUnlock, press, message, waiting = false, busy = false, nav, clock, old, note }: LockCardProps) {
  const card = useRef<HTMLDivElement>(null), field = useRef<HTMLInputElement>(null), id = useId();
  useLayoutEffect(() => coverRest(card.current!), []);
  // A field that was closed has lost the focus: it takes it again after each try. Not in the tablet, where the sim's keys would then leave the aircraft.
  useEffect(() => { if (!__TABLET__ && !waiting && !busy) field.current!.focus(); }, [waiting, busy]);
  const send = () => {
    const pin = field.current!.value;
    if (waiting || busy || !pin) return;
    field.current!.value = '';
    onUnlock(pin);
  };
  return (
    <div className="wl-lock-card" ref={card} role="dialog" aria-modal="true" aria-labelledby={`${id}title`}>
      <div className="wl-lock-card__nav"><NavRail {...nav} /></div>
      <Header clock={clock} old={old} />
      <div className="wl-lock-card__middle">
        <Mark className="wl-lock-card__mark" />
        <h1 className="wl-lock-card__title" id={`${id}title`}>{title}</h1>
        <div className="wl-pin-field">
          <label className="wl-pin-field__label" htmlFor={`${id}pin`}>{label}</label>
          <input className="wl-pin-field__input" id={`${id}pin`} ref={field} type="password" inputMode="numeric" maxLength={8} autoComplete="off"
            disabled={waiting || busy} aria-invalid={message ? true : undefined} aria-describedby={message ? `${id}message` : undefined}
            onKeyDown={(e) => { if (e.key === 'Enter') send(); }} />
          <p className="wl-pin-field__error" id={`${id}message`} role="status">{message}</p>
        </div>
        <Button press={press} onPress={send} busy={busy} disabled={waiting}>{unlock}</Button>
        {note && <p className="wl-lock-card__note">{note}</p>}
      </div>
    </div>
  );
}
