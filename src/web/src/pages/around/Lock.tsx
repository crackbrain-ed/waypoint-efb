// The locked page: the PIN, the time, the places and how much waits. The core tells a locked page nothing else.
import { useState } from 'react';
import { forgot, waitWords, waits } from '../../lockWords.ts';
import { useSecond } from '../../useSecond.ts';
import { LockCard } from '../../ui/shell/LockCard.tsx';
import type { Actions } from '../../wire/actions.ts';
import { formatTime } from '../../wire/format.ts';
import type { Place } from '../../wire/place.ts';
import { places } from '../registry.ts';

const keys = { label: 'Keys for the PIN', clear: 'Clear', back: 'Delete' };

/** What the core tells a locked page. */
export interface Locked { waitSeconds: number; asksWaiting: number; messagesWaiting?: number; /** Where this page is: missing until the core said so. */ here?: Place }

/** The PIN goes from the field to the core and is kept nowhere. The app decides when it is locked; this only asks to open it. */
export function Lock({ lock, actions }: { lock: Locked; actions: Actions }) {
  const [error, setError] = useState<string | null>(null), [busy, setBusy] = useState(false), now = useSecond();
  const unlock = async (pin: string) => {
    setBusy(true);
    setError(null);
    const went = await actions.press('lock.unlock', { pin });
    setBusy(false);
    // How long to wait comes with the lock's own state.
    // A locked page learns of it by this very press: then it is a refusal without a code.
    if (went.end === 'lost' || (went.end === 'refused' && !went.code)) setError("wayPoint isn't answering. Check that it is running on the PC, then enter the PIN again.");
    else if (went.end === 'refused') setError(went.code === 'pin-wait' ? null : [went.says, went.fix].filter(Boolean).join(' '));
  };
  const waiting = lock.waitSeconds > 0, notes = [...(lock.asksWaiting > 0 ? [waits(lock.asksWaiting, 'ask')] : []), ...(lock.messagesWaiting ? [waits(lock.messagesWaiting, 'message')] : [])];
  return (
    <div className="wl-root">
      <LockCard title="Unlock wayPoint" label="PIN" unlock="Unlock" onUnlock={(pin) => void unlock(pin)} press="lock.unlock" pinPress="lock.pin" onType={() => setError(null)} keys={keys}
        message={(waiting ? waitWords(lock.waitSeconds) : error) ?? undefined} waiting={waiting} busy={busy} clock={formatTime(now)} nav={{ places, label: 'Places', mark: 'wayPoint' }} help={!__TABLET__ && lock.here === 'pc' ? forgot.pc : forgot.device} notes={notes} wire="lock.card" />
    </div>
  );
}
