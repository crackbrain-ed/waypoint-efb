import { useContext } from 'react';
import { LockContext } from '../lockContext.ts';
import { Icon } from './Icon.tsx';

export { LockContext, type LockContextValue, type PhoneApi, type PinApi } from '../lockContext.ts';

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
