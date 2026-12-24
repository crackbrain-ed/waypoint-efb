import { useId, type ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { Switch } from '../form/Switch.tsx';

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
  /** The name of a step's switch. */
  switchName: (step: string) => string;
  /** On a device: a word in place of each switch. */
  readOnly?: { on: string; off: string };
}

/** The line standing up: the steps of a flight from top to bottom, and who does each of them. */
export function StepList({ steps, onOpen, onSwitch, press, switchName, readOnly }: StepListProps) {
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
          {s.link ? <Button kind="link" press={s.link.press} onPress={s.link.onPress}>{s.link.text}</Button>
            : readOnly ? <span className="wl-step-list__by">{s.on ? readOnly.on : readOnly.off}</span>
            : <Switch on={s.on} label={switchName(s.name)} press={press.on} busy={s.busy} onPress={(on) => onSwitch(s.id, on)} />}
          {s.open && s.children && <div className="wl-step-list__open" id={id + s.id}>{s.children}</div>}
        </li>
      ))}
    </ol>
  );
}
