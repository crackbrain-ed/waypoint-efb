import type { ReactNode } from 'react';
import { Icon } from './Icon.tsx';

export interface ButtonProps {
  /** One filled button for the next step; quiet or link for the rest. */
  kind?: 'filled' | 'quiet' | 'link';
  icon?: string;
  children: ReactNode;
  /** The press's id, for the wiring. */
  press: string;
  onPress: () => void;
  /** wayPoint is doing it: the words say what, and it can't be pressed again. */
  busy?: boolean;
  disabled?: boolean;
  wide?: boolean;
  /** A link beside words in one line. */
  beside?: boolean;
  /** In a row of its own: a word narrower than a finger begins at the left of its place. */
  start?: boolean;
  /** What a screen reader says in place of the words, where they are heard without what stands around them: "Change: Example". */
  name?: string;
  /** It opens something in the page: whether that is open. */
  opens?: boolean;
  /** Its press is over: only its place is kept, empty. */
  gone?: boolean;
}

export function Button({ kind = 'filled', icon, children, press, onPress, busy = false, disabled = false, wide = false, beside = false, start = false, name: said, opens, gone = false }: ButtonProps) {
  const name = ['wl-button', kind !== 'filled' && `wl-button--${kind}`, wide && 'wl-button--wide', beside && 'wl-button--beside', start && 'wl-button--start'].filter(Boolean).join(' ');
  if (gone) return <span className={name} data-gone="true" aria-hidden="true">{icon && <Icon name={icon} size={18} />}{children}</span>;
  return (
    <button type="button" className={name} aria-label={said} aria-expanded={opens} data-press={press} disabled={disabled || busy} aria-busy={busy || undefined} onClick={() => onPress()}>
      {icon && <Icon name={icon} size={18} />}
      {children}
    </button>
  );
}
