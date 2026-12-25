import { useEffect, useId, useImperativeHandle, useRef, type Ref } from 'react';

/** What the page around the field can do with it: a button beside it, or a second field to compare. */
export interface PinHandle {
  /** The same as Enter. */
  done(): void;
  read(): string;
  focus(): void;
  clear(): void;
}

export interface PinFieldProps {
  label: string;
  /** At most so many digits. */
  digits: number;
  press: string;
  /** Told the PIN by Enter or `done()`; an empty field tells nothing. The field is empty after it, unless the page says `keep`. */
  onDone: (pin: string) => void;
  /** The page compares two fields: the PIN stays until `clear()`. */
  keep?: boolean;
  /** Under the field, always: how many digits it takes. */
  help?: string;
  /** Something was typed or taken away, by the keyboard or the tablet's keys: the page takes a "Wrong PIN." away. It is not told what. */
  onType?: () => void;
  /** A wrong PIN, or how long to wait. */
  error?: string;
  /** Too many tries: closed until the wait is over. */
  waiting?: boolean;
  /** At the left, among other fields. */
  start?: boolean;
  /** The PIN is on its way. */
  busy?: boolean;
  /** The field takes the focus when it comes and each time it opens again. Never in the tablet, where the sim's keys would then leave the aircraft. */
  focus?: boolean;
  /** The words of the tablet's own keys: the name of the group, all away, the last one away. */
  keys: { label: string; clear: string; back: string };
  /** The tablet has no keyboard: the digits are pressed on the page. */
  tablet?: boolean;
  ref?: Ref<PinHandle>;
}

const DIGITS = ['1', '2', '3', '4', '5', '6', '7', '8', '9'];

/** A PIN, as dots. It stands in the field only: not in the state, not in an attribute. */
export function PinField({ label, digits, press, onDone, keep = false, help, onType, error, waiting = false, busy = false, focus = false, keys, tablet = __TABLET__, start = false, ref }: PinFieldProps) {
  const field = useRef<HTMLInputElement>(null), id = useId(), closed = waiting || busy;
  useEffect(() => { if (focus && !tablet && !closed) field.current!.focus(); }, [focus, tablet, closed]);
  const done = () => {
    const pin = field.current!.value;
    if (closed || !pin) return;
    if (!keep) field.current!.value = '';
    onDone(pin);
  };
  useImperativeHandle(ref, () => ({ done, read: () => field.current!.value, focus: () => field.current!.focus(), clear: () => { field.current!.value = ''; } }));
  const key = (text: string, change: (pin: string) => string) => (
    <button type="button" className="wl-button wl-button--quiet" key={text} data-press={press} disabled={closed}
      onClick={() => { field.current!.value = change(field.current!.value).slice(0, digits); onType?.(); }}>{text}</button>
  );
  const digit = (text: string) => key(text, (pin) => pin + text);
  return (
    <div className={start ? 'wl-pin-field wl-pin-field--start' : 'wl-pin-field'} data-keys={tablet || undefined}>
      <label className="wl-pin-field__label" htmlFor={id}>{label}</label>
      <input className="wl-pin-field__input" id={id} ref={field} type="password" inputMode="numeric" maxLength={digits} autoComplete="off" data-press={press} disabled={closed}
        aria-busy={busy || undefined} aria-invalid={error ? true : undefined} aria-describedby={[help && `${id}help`, error && `${id}error`].filter(Boolean).join(' ') || undefined}
        onChange={() => onType?.()} onKeyDown={(e) => { if (e.key === 'Enter') done(); }} />
      {help && <p className="wl-pin-field__help" id={`${id}help`}>{help}</p>}
      <p className="wl-pin-field__error" id={`${id}error`} role="status">{error}</p>
      {tablet && (
        <div className="wl-pin-field__keys" role="group" aria-label={keys.label}>
          {DIGITS.map(digit)}
          {key(keys.clear, () => '')}
          {digit('0')}
          {key(keys.back, (pin) => pin.slice(0, -1))}
        </div>
      )}
    </div>
  );
}
