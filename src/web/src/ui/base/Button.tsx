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
}

export function Button({ kind = 'filled', icon, children, press, onPress, busy = false, disabled = false, wide = false }: ButtonProps) {
  const name = ['wl-button', kind !== 'filled' && `wl-button--${kind}`, wide && 'wl-button--wide'].filter(Boolean).join(' ');
  return (
    <button type="button" className={name} data-press={press} disabled={disabled || busy} aria-busy={busy || undefined} onClick={() => onPress()}>
      {icon && <Icon name={icon} size={18} />}
      {children}
    </button>
  );
}
