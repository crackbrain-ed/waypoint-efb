import { useRef, useState } from 'react';
import { Button } from '../base/Button.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { PinField, type PinHandle } from './PinField.tsx';

export interface PinPart {
  press: string;
  fields: readonly { id: string; label: string; help?: string }[];
  /** On the button. */
  text: string;
  /** What is wrong with what was typed, by the place of the field; nothing when it may go out. */
  check?: (typed: readonly string[]) => { field: number; text: string } | null;
  /** Why the last try was refused, at one of the fields. */
  wrong?: { field: number; text: string } | null;
  /** How long to wait after too many tries: closed until it is over. */
  waits?: string;
  keys: { label: string; clear: string; back: string };
}
export interface PinFormProps extends PinPart {
  busy?: boolean;
  /** Why nothing was changed, where no field is the reason. */
  says?: string;
  onDone: (typed: readonly string[]) => void;
}

const DIGITS = 8;

/** The fields of a PIN and the button that saves them. What is typed stands in the fields only, and is handed on once. */
export function PinForm({ press, fields, text, check, wrong, waits, keys, busy = false, says, onDone }: PinFormProps) {
  const at = useRef<(PinHandle | null)[]>([]), [fault, setFault] = useState<{ field: number; text: string } | null>(null), [over, setOver] = useState<PinPart['wrong']>(null);
  // A refusal goes with the next digit; a new one is another object.
  const told = fault ?? (wrong !== over ? wrong : null);
  const done = () => {
    if (busy || waits) return;
    const now = fields.map((_, i) => at.current[i]!.read()), bad = check?.(now) ?? null;
    setFault(bad);
    if (!bad) onDone(now);
  };
  return (
    <div className="wl-pin-form">
      {fields.map((f, i) => (
        <PinField key={f.id} ref={(one) => { at.current[i] = one; }} label={f.label} help={f.help} digits={DIGITS} press={press} keep start keys={keys} waiting={!!waits} busy={busy}
          error={told?.field === i ? told.text : undefined} onType={() => { setFault(null); setOver(wrong); }}
          onDone={() => { if (i === fields.length - 1) done(); else at.current.find((_, j) => j > i)!.focus(); }} />
      ))}
      {(waits ?? says) && <Sentence tone="caution" icon="needs-you">{waits ?? says ?? ''}</Sentence>}
      <Button kind="quiet" press={press} busy={busy} disabled={!!waits} onPress={done}>{text}</Button>
    </div>
  );
}
