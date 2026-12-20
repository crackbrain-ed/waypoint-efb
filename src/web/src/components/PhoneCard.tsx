import { useCallback, useContext, useEffect, useRef, useState } from 'react';
import type { PhoneView } from '../answer.ts';
import { Icon } from './Icon.tsx';
import { LockContext } from './LockButton.tsx';
import { checkNew, codeOf, PinField, wordsOf } from './PinFields.tsx';
import { QrCode } from './QrCode.tsx';
import { SwitchRow } from './Rows.tsx';
import { Select } from './Select.tsx';
import { Tip } from './Tip.tsx';
import { tips } from '../tips.ts';

/** Copies a line when the browser lets a page do it; on plain http from a phone it often does not, and then there is no button. */
function CopyButton({ text, label }: { text: string; label: string }) {
  const [done, setDone] = useState(false);
  if (typeof navigator === 'undefined' || !navigator.clipboard) return null;
  const copy = () => navigator.clipboard.writeText(text).then(() => setDone(true), () => setDone(false));
  return (
    <button type="button" className="wp-button wp-button--sm" aria-label={label} onClick={() => void copy()}>
      <Icon name="copy" />{done ? 'Copied' : 'Copy'}
    </button>
  );
}

const firewallWords = {
  'likely-blocked': 'Windows Firewall will probably stop phones. In an administrator terminal, run:',
  'cant-tell': "wayPoint can't tell whether Windows Firewall lets phones in. If the phone can't open the address, run this in an administrator terminal:",
} as const;

/** "Phone and tablet": the one switch that serves this page on the home network, with the address to open it at. */
export function PhoneCard() {
  const { phone, here, pin, pinSet } = useContext(LockContext);
  const [view, setView] = useState<PhoneView | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [setting, setSetting] = useState(false);
  const [draft, setDraft] = useState({ pin: '', repeat: '' });
  const [error, setError] = useState<{ field: 'pin' | 'repeat'; text: string } | null>(null);
  // A second press is ignored while the first has no answer.
  const pressing = useRef(false);

  // Only the newest answer is shown: a read that lands after a press must not undo it.
  const newest = useRef(0);
  const reread = useCallback(() => {
    const mine = ++newest.current;
    return phone.get().then((v) => { if (newest.current === mine) setView(v); return v; }, (e) => { if (newest.current === mine) setProblem(wordsOf(e)); return null; });
  }, [phone]);
  useEffect(() => { void reread(); }, [reread, pinSet]);

  const press = async (call: () => Promise<PhoneView>) => {
    if (pressing.current) return;
    pressing.current = true;
    setBusy(true);
    setProblem(null);
    const mine = ++newest.current;
    try {
      const answer = await call();
      if (newest.current === mine) setView(answer);
    } catch (e) {
      if (codeOf(e) === 'locked') return;
      // A refusal changes nothing: the view stays as it was, with the words and the fix.
      const fix = (e as { fix?: string | null }).fix;
      setProblem(fix ? `${wordsOf(e)} ${fix}` : wordsOf(e));
      void reread();
    } finally {
      pressing.current = false;
      setBusy(false);
    }
  };

  const setPinThenOn = async () => {
    const bad = checkNew(draft.pin, draft.repeat);
    if (bad) return setError(bad);
    setError(null);
    pressing.current = true;
    setBusy(true);
    try {
      await pin.set(draft.pin);
      setSetting(false);
      setDraft({ pin: '', repeat: '' });
    } catch (e) {
      if (codeOf(e) !== 'locked') setProblem(wordsOf(e));
      return;
    } finally {
      pressing.current = false;
      setBusy(false);
    }
    await press(() => phone.set(true));
  };

  if (!view) return problem ? <p className="wp-field__error" role="alert">{problem}</p> : null;
  const onDevice = here === 'device';
  const noPin = !view.pinSet;
  const gone = view.on && view.address !== null && !view.addresses.some((a) => a.address === view.address);
  return (
    <section className="wp-card wp-card--compact wp-phone" aria-label="Phone and tablet">
      <SwitchRow icon="tablet" title="Open wayPoint on my phone or tablet" on={view.on} tip={<Tip id="tip-tablet" about="Open on a tablet">{tips.tablet}</Tip>}
        note={onDevice ? 'Turned on and off on the PC.' : undefined}
        busy={busy || onDevice || (noPin && !view.on)} toggle={(on) => void press(() => phone.set(on))} />
      {problem && <p className="wp-field__error" role="alert">{problem}</p>}
      {noPin && !onDevice && (
        <div className="wp-conn__edit" hidden={false}>
          <p className="wp-inline-note"><Icon name="info" />Set a PIN first: phones and tablets need it.</p>
          {!setting ? (
            <div className="wp-conn__edit-row">
              <button type="button" className="wp-button wp-button--sm" onClick={() => setSetting(true)}>Set PIN</button>
            </div>
          ) : (
            <>
              <PinField id="phone-pin-new" label="New PIN" help="4 to 8 digits." value={draft.pin} error={error?.field === 'pin' ? error.text : null}
                disabled={busy} onChange={(v) => { setDraft({ ...draft, pin: v }); setError(null); }} />
              <PinField id="phone-pin-repeat" label="Repeat the PIN" value={draft.repeat} error={error?.field === 'repeat' ? error.text : null}
                disabled={busy} onChange={(v) => { setDraft({ ...draft, repeat: v }); setError(null); }} onEnter={() => void setPinThenOn()} />
              <div className="wp-conn__edit-row">
                <button type="button" className="wp-button wp-button--primary wp-button--sm" disabled={busy} onClick={() => void setPinThenOn()}>Save PIN and turn on</button>
              </div>
            </>
          )}
        </div>
      )}
      {view.on && !view.listening && view.problem && (
        <p className="wp-inline-note wp-phone__problem"><Icon name="info" />{view.problem.fix ? `${view.problem.message} ${view.problem.fix}` : view.problem.message}</p>
      )}
      {view.on && !view.url && !(!view.listening && view.problem) && (
        <p className="wp-inline-note wp-phone__cant-tell"><Icon name="info" />wayPoint found no address for your phone. Is this PC on your network?</p>
      )}
      {view.url && (
        <div className="wp-phone__open">
          <p className="wp-phone__url">
            <span className="wp-phone__label">Open this on the phone</span>
            <code className="wp-phone__address">{view.url}</code>
            <CopyButton text={view.url} label="Copy the address" />
          </p>
          <QrCode url={view.url} />
          {gone && <p className="wp-inline-note"><Icon name="info" />This address is no longer this PC's. Pick another.</p>}
          {(view.addresses.length > 1 || gone) && !onDevice && (
            <div className="wp-field">
              <span className="wp-field__label" id="phone-address-label">Address</span>
              <Select id="phone-address" labelId="phone-address-label" value={view.address} placeholder="Pick an address"
                choices={view.addresses.map((a) => ({ value: a.address, label: `${a.name} — ${a.address}` }))}
                onPick={(address) => void press(() => phone.set(true, address))} />
            </div>
          )}
          {view.firewall && view.firewall !== 'open' && view.fix && (
            <div className="wp-phone__firewall">
              <p className="wp-inline-note"><Icon name="info" />{firewallWords[view.firewall]}</p>
              <p className="wp-phone__command"><code>{view.fix}</code><CopyButton text={view.fix} label="Copy the command" /></p>
              <p className="wp-field__help">If this Wi-Fi is a public network in Windows, set it as a private network too.</p>
            </div>
          )}
          {onDevice ? null : (
            <p className="wp-phone__devices">
              <span>Signed-in phones and tablets: {view.devices}</span>
              <button type="button" className="wp-button wp-button--ghost wp-button--sm" disabled={busy || view.devices === 0}
                onClick={() => void press(() => phone.signOut())}>Sign out all</button>
            </p>
          )}
        </div>
      )}
    </section>
  );
}
