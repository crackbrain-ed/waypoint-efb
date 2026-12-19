import { createContext, useContext } from 'react';
import type { Here, PhoneView, PinSettings } from '../answer.ts';
import { Icon } from './Icon.tsx';

/** What the page can do with the PIN. `set` takes the new PIN and, for a change, the current one. */
export interface PinApi {
  get: () => Promise<PinSettings>;
  set: (pin: string, current?: string) => Promise<unknown>;
  remove: (current: string) => Promise<unknown>;
  setLockAfter: (minutes: number) => Promise<unknown>;
}

/** What the page can do with the phone and tablet switch. Turning it on and off is the PC's. */
export interface PhoneApi {
  get: () => Promise<PhoneView>;
  set: (on: boolean, address?: string) => Promise<PhoneView>;
  signOut: () => Promise<PhoneView>;
}

export interface LockContextValue { pinSet: boolean; lockNow: () => void; pin: PinApi; phone: PhoneApi; here: Here }

const refused = () => Promise.reject(new Error("wayPoint isn't answering"));

export const LockContext = createContext<LockContextValue>({
  pinSet: false, lockNow: () => {}, pin: { get: refused, set: refused, remove: refused, setLockAfter: refused },
  phone: { get: refused, set: refused, signOut: refused }, here: 'pc',
});

/** Locks this screen. Drawn only while a PIN is set. */
export function LockButton() {
  const { pinSet, lockNow } = useContext(LockContext);
  if (!pinSet) return null;
  return (
    <button type="button" className="wp-button wp-button--icon wp-button--ghost" aria-label="Lock" onClick={lockNow}>
      <Icon name="lock" />
    </button>
  );
}
