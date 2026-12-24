import { useId } from 'react';
import { WorkingRing } from '../base/WorkingRing.tsx';
import { useName } from './rowName.ts';

export interface SwitchProps {
  on: boolean;
  /** Not needed in a Row: the switch has the row's. */
  label?: string;
  press: string;
  /** Told what the pilot wants: on or off. */
  onPress: (on: boolean) => void;
  /** It is being saved: the ring turns and a press does nothing. It keeps the focus. */
  busy?: boolean;
  disabled?: boolean;
  /** Beside it: why it is off, why it was refused, where it can be changed. */
  note?: string;
}

/** On or off, by position and fill; a screen reader says the word. */
export function Switch({ on, label, press, onPress, busy = false, disabled = false, note }: SwitchProps) {
  const name = useName(label), id = useId();
  return (
    <span className="wl-switch__with">
      <span className="wl-switch__note" id={id} role="status">{note}</span>
      {busy && <WorkingRing icon="hourglass" work />}
      <button type="button" className="wl-switch" role="switch" aria-checked={on} {...name} aria-describedby={[name['aria-describedby'], note && id].filter(Boolean).join(' ') || undefined}
        data-press={press} disabled={disabled} aria-busy={busy || undefined} onClick={() => { if (!busy) onPress(!on); }}>
        <span className="wl-switch__track"><span className="wl-switch__knob" /></span>
      </button>
    </span>
  );
}
