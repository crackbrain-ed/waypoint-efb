import { useEffect, useRef, useState } from 'react';
import type { LockState } from '../answer.ts';
import { formatTime } from '../viewModel.ts';
import { Mark } from './Mark.tsx';
import { NavRail } from './NavRail.tsx';
import { codeOf, wordsOf } from './PinFields.tsx';

/** Up to 120 s in seconds, above that in whole minutes rounded up. */
export const waitWords = (seconds: number) => `Wait ${seconds > 120 ? `${Math.ceil(seconds / 60)} min` : `${seconds} s`}, then try again.`;

const waits = (n: number, what: string) => `${n} ${what}${n === 1 ? ' is' : 's are'} waiting`;

/** The tablet's keys for the PIN. A press that comes before the last one is drawn still counts. */
const PinKeys = ({ disabled, press }: { disabled: boolean; press: (next: (pin: string) => string) => void }) => (
  <div className="tablet-keys" role="group" aria-label="Keys for the PIN">
    {['1', '2', '3', '4', '5', '6', '7', '8', '9', 'Clear', '0', 'Delete'].map((key) => (
      <button type="button" className="wp-button" key={key} disabled={disabled}
        onClick={() => press((pin) => (key === 'Clear' ? '' : key === 'Delete' ? pin.slice(0, -1) : (pin + key).slice(0, 8)))}>{key}</button>
    ))}
  </div>
);

/** The page while it is locked: the card and nothing of the flight. The PIN lives in this component's state only. */
export function LockScreen({ lock, unlock }: { lock: LockState; unlock: (pin: string) => Promise<void> }) {
  const [pin, setPin] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [now, setNow] = useState(() => new Date().toISOString());
  const input = useRef<HTMLInputElement>(null);
  useEffect(() => {
    const tick = window.setInterval(() => setNow(new Date().toISOString()), 1000);
    return () => window.clearInterval(tick);
  }, []);
  const waiting = lock.waitSeconds > 0;
  // A disabled field loses the focus: it takes it again when the wait ends and after each try.
  // Not in the tablet: with the focus here the sim's keys would leave the aircraft. The PIN is pressed on the page's own keys.
  useEffect(() => { if (!__TABLET__ && !waiting && !busy) input.current?.focus(); }, [waiting, busy]);

  const submit = async () => {
    if (busy || waiting || pin === '') return;
    setBusy(true);
    try {
      await unlock(pin);
    } catch (e) {
      setError(codeOf(e) === 'pin-wait' ? null : wordsOf(e));
    } finally {
      setPin('');
      setBusy(false);
    }
  };
  const message = waiting ? waitWords(lock.waitSeconds) : error;
  return (
    <div className="wp-app">
      <NavRail snapshot={null} locked />
      <header className="wp-app__header wp-flight-header">
        <div className="wp-flight-header__end">
          <div className="wp-clock"><time className="wp-clock__utc" dateTime={now}>{formatTime(now)}</time></div>
        </div>
      </header>
      <main className="wp-app__main">
        <div className="wp-wizard__column">
          <section className="wp-card">
            <h1 className="wp-visually-hidden" tabIndex={-1}>Unlock wayPoint</h1>
            <span className="wp-wizard__brand">
              <span className="wp-nav-rail__mark" aria-hidden="true"><Mark /></span>wayPoint
            </span>
            <div className="wp-field">
              <label className="wp-field__label" htmlFor="unlock-pin">PIN</label>
              <input className="wp-input" id="unlock-pin" ref={input} type="password" inputMode="numeric" maxLength={8} autoComplete="off"
                value={pin} disabled={waiting} aria-invalid={message ? true : undefined} aria-describedby={message ? 'unlock-error' : undefined}
                onChange={(e) => { setError(null); setPin(e.target.value); }}
                onKeyDown={(e) => { if (e.key === 'Enter') void submit(); }} />
              {__TABLET__ ? (
                <>
                  <p className="wp-field__error" id="unlock-error">{message}</p>
                  <PinKeys disabled={waiting || busy} press={(next) => { setError(null); setPin(next); }} />
                </>
              ) : <p className="wp-field__error" id="unlock-error">{message}</p>}
            </div>
            <button type="button" className="wp-button wp-button--primary" disabled={waiting || busy} onClick={() => void submit()}>Unlock</button>
            {lock.asksWaiting > 0 && <p className="wp-field__help">{waits(lock.asksWaiting, 'ask')}</p>}
            {!!lock.messagesWaiting && <p className="wp-field__help">{waits(lock.messagesWaiting, 'message')}</p>}
          </section>
        </div>
      </main>
    </div>
  );
}
