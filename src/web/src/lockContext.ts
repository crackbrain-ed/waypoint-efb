// What the page can do with the PIN, the lock and the phone switch.
import { createContext } from 'react';
import type { Here, PhoneView, PinSettings } from './answer.ts';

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
