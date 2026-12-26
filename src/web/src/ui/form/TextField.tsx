import { useEffect, useId, useRef, useState } from 'react';
import { Button } from '../base/Button.tsx';
import { WorkingRing } from '../base/WorkingRing.tsx';
import { useName } from './rowName.ts';

export interface TextFieldProps {
  /** Not needed in a Row: the field has the row's. */
  label?: string;
  /** What is saved. Never given for a secret, and not shown if it is. */
  value?: string;
  /** In the empty field: an example, or that a secret is saved. */
  hint?: string;
  /** A code turns into capitals as it is typed; a secret shows as dots and never comes back. */
  kind?: 'text' | 'code' | 'number' | 'secret';
  /** At most so many letters. */
  most?: number;
  press: string;
  /** The word on the button, and its name for a screen reader, which hears it without the field: "Save: Pilot name". Without a button Enter saves. */
  save?: { text: string; name: string };
  onSave?: (value: string) => void;
  /** Each change, for a page with a button of its own. */
  onType?: (value: string) => void;
  /** It is on its way. When this ends without an `error`, the field shows `value` again. */
  busy?: boolean;
  /** It was not saved, and nothing is wrong with it: what was typed stays. */
  kept?: boolean;
  /** Of a secret: what was typed is gone with the press, also when it is refused. */
  once?: boolean;
  /** Why it was refused. What was typed stays. */
  error?: string;
  /** What is going on or was done: "Saving", "Saved". */
  note?: string;
  disabled?: boolean;
  /** The one field of a page that asks one question: large, on a line of its own. */
  large?: boolean;
}

/** A line to type in. */
export function TextField({ label, value = '', hint, kind = 'text', most, press, save, onSave, onType, busy = false, kept = false, once = false, error, note, disabled = false, large = false }: TextFieldProps) {
  const secret = kind === 'secret', id = useId(), name = useName(undefined), field = useRef<HTMLInputElement>(null), was = useRef(busy);
  const [typed, setTyped] = useState<string | null>(null), [given, setGiven] = useState(false);
  useEffect(() => {
    if (was.current && !busy && !error && !kept) {
      setTyped(null);
      setGiven(false);
      if (secret) field.current!.value = '';
    }
    was.current = busy;
  }, [busy, error, kept, secret]);
  const change = (one: HTMLInputElement) => {
    if (kind === 'code') {
      const at = one.selectionStart;
      one.value = one.value.toUpperCase();
      one.setSelectionRange(at, at);
    }
    // A secret stays in the field: React would write a value it holds into the page as an attribute.
    if (secret) setGiven(one.value !== ''); else setTyped(one.value);
    onType?.(one.value);
  };
  const send = () => {
    const now = field.current!.value;
    if (busy || disabled || (secret && !now)) return;
    if (secret && once) {
      field.current!.value = '';
      setGiven(false);
    }
    onSave?.(now);
  };
  return (
    <div className={large ? 'wl-text-field wl-text-field--large' : 'wl-text-field'} data-state={error ? 'refused' : undefined}>
      {label !== undefined && <label className="wl-text-field__label" htmlFor={id}>{label}</label>}
      <div className="wl-text-field__line">
        <input className="wl-text-field__input" id={id} ref={field} type={secret ? 'password' : 'text'} inputMode={kind === 'number' ? 'numeric' : undefined}
          {...(secret ? {} : { value: typed ?? value })} placeholder={hint} maxLength={most} autoComplete="off" autoCapitalize={kind === 'code' ? 'characters' : 'off'} spellCheck={false}
          aria-labelledby={label === undefined ? name['aria-labelledby'] : undefined} aria-invalid={error ? true : undefined}
          aria-describedby={[name['aria-describedby'], error && `${id}error`, note && `${id}note`].filter(Boolean).join(' ') || undefined}
          data-press={press} disabled={disabled} readOnly={busy} aria-busy={busy || undefined}
          onChange={(e) => change(e.target)} onKeyDown={(e) => { if (e.key === 'Enter') send(); }} />
        {busy && <WorkingRing icon="hourglass" work />}
        {save && <Button kind="quiet" press={press} onPress={send} busy={busy} disabled={disabled || (secret && !given)}><span aria-hidden="true">{save.text}</span><span className="wl-said">{save.name}</span></Button>}
      </div>
      <span className="wl-text-field__error" id={`${id}error`} role="status">{error}</span>
      <span className="wl-text-field__note" id={`${id}note`} role="status">{note}</span>
    </div>
  );
}
