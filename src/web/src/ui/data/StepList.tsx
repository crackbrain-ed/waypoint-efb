import { useId, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { WorkingRing } from '../base/WorkingRing.tsx';

export interface ListedStep {
  id: string;
  icon: string;
  name: string;
  /** Who does it: "wayPoint, on the planner's page", "you". */
  by: string;
  /** wayPoint does it: solid. Off: the pilot does, dotted. */
  on: boolean;
  open: boolean;
  /** The change is being saved. */
  busy?: boolean;
  /** In place of the switch: where it can be changed. */
  link?: { text: string; press: string; onPress: () => void };
  /** Its rows, seen while it is open. */
  children?: ReactNode;
}
export interface StepListProps {
  steps: readonly ListedStep[];
  onOpen: (id: string, open: boolean) => void;
  onSwitch: (id: string, on: boolean) => void;
  /** The presses' ids, for the wiring. */
  press: { open: string; on: string };
  /** What a screen reader calls the control of a step: "wayPoint does it: Make the plan". */
  controlName: (step: string) => string;
  /** On a device: a word in place of each control, also where a link would stand. */
  readOnly?: { on: string; off: string };
}

/** Who does a step: wayPoint or the pilot. A part of its own, not the switch of a setting: what it looks like is changed here and in the style of the list. */
function StepControl({ on, name, press, busy = false, onPress }: { on: boolean; name: string; press: string; busy?: boolean; onPress: (on: boolean) => void }) {
  return (
    <span className="wl-step-list__does">
      {busy && <WorkingRing icon="hourglass" work />}
      <button type="button" className="wl-step-list__control" role="switch" aria-checked={on} aria-label={name} data-press={press} aria-busy={busy || undefined} onClick={() => { if (!busy) onPress(!on); }}>
        <span className="wl-step-list__track"><span className="wl-step-list__knob" /></span>
      </button>
    </span>
  );
}

/** The line standing up: the steps of a flight from top to bottom, and who does each of them. */
export function StepList({ steps, onOpen, onSwitch, press, controlName, readOnly }: StepListProps) {
  const id = useId();
  return (
    <ol>
      {steps.map((s) => (
        <li className="wl-step-list__step" data-on={s.on} key={s.id}>
          <span className="wl-step-list__mark"><Icon name={s.icon} size={18} /></span>
          <button type="button" className="wl-step-list__name" data-press={press.open} aria-expanded={s.open} aria-controls={s.open && s.children ? id + s.id : undefined} onClick={() => onOpen(s.id, !s.open)}>
            <span className="wl-step-list__word">{s.name}</span>{' '}
            <span className="wl-step-list__by">{s.by}</span>
          </button>
          {readOnly ? <span className="wl-step-list__by">{s.on ? readOnly.on : readOnly.off}</span>
            : s.link ? <Button kind="link" press={s.link.press} onPress={s.link.onPress}>{s.link.text}</Button>
            : <StepControl on={s.on} name={controlName(s.name)} press={press.on} busy={s.busy} onPress={(on) => onSwitch(s.id, on)} />}
          {s.open && s.children && <div className="wl-step-list__open" id={id + s.id}>{s.children}</div>}
        </li>
      ))}
    </ol>
  );
}
