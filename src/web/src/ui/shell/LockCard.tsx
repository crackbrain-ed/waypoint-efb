import { useId, useLayoutEffect, useRef } from 'react';
import { Button } from '../base/Button.tsx';
import { PinField, type PinFieldProps, type PinHandle } from '../form/PinField.tsx';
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
  /** The field and its keys: what is pressed there stays in the page. */
  pinPress: string;
  /** Something was typed: the page takes a "Wrong PIN." away. */
  onType?: () => void;
  keys: PinFieldProps['keys'];
  tablet?: boolean;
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
  /** What to do without the PIN. */
  help?: string;
  /** How much waits for the pilot, and nothing of what it is. */
  notes?: readonly string[];
  /** Its id, for the wiring. */
  wire?: string;
}

/** The lock over the whole page. The rest of the page can't be reached while it is there. The PIN stands in the field only: not in the state, not in an attribute. */
export function LockCard({ title, label, unlock, onUnlock, press, pinPress, onType, keys, tablet, message, waiting = false, busy = false, nav, clock, old, help, notes = [], wire }: LockCardProps) {
  const card = useRef<HTMLDivElement>(null), field = useRef<PinHandle>(null), id = useId();
  useLayoutEffect(() => coverRest(card.current!), []);
  return (
    <div className="wl-lock-card" ref={card} data-v={wire} role="dialog" aria-modal="true" aria-labelledby={`${id}title`}>
      <div className="wl-lock-card__nav"><NavRail {...nav} /></div>
      <Header clock={clock} old={old} />
      <div className="wl-lock-card__middle">
        <div className="wl-lock-card__brand">
          <Mark className="wl-lock-card__mark" />
          <h1 className="wl-lock-card__title" id={`${id}title`}>{title}</h1>
        </div>
        <PinField ref={field} label={label} digits={8} press={pinPress} onDone={onUnlock} onType={onType} error={message} waiting={waiting} busy={busy} focus keys={keys} tablet={tablet} />
        <Button press={press} onPress={() => field.current!.done()} busy={busy} disabled={waiting}>{unlock}</Button>
        {help && <p className="wl-lock-card__note">{help}</p>}
        {notes.map((note) => <p className="wl-lock-card__note" key={note}>{note}</p>)}
      </div>
    </div>
  );
}
