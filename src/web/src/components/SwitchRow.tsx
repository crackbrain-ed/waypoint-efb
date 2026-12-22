/** One thing wayPoint does for the pilot, and its switch. */
export function SwitchRow({ id, label, help, on, busy, set }: { id: string; label: string; help?: string; on: boolean; busy: boolean; set: (on: boolean) => void }) {
  return (
    <label className="wp-choice wp-choice--spread" data-disabled={busy || undefined}>
      <span className="wp-choice__text">
        <span className="wp-choice__label" id={`${id}-label`}>{label}</span>
        {help && <span className="wp-choice__help" id={`${id}-help`}>{help}</span>}
      </span>
      <button type="button" className="wp-switch" role="switch" aria-checked={on} aria-labelledby={`${id}-label`}
        aria-describedby={help ? `${id}-help` : undefined} disabled={busy} onClick={() => set(!on)}><span className="wp-switch__thumb" /></button>
    </label>
  );
}

/** "Book for me in vAMSYS", the same in the account and where the pilot first adds the airline. What it means for the account is said with it. */
export function BookForMe({ on, busy, set }: { on: boolean; busy: boolean; set: (on: boolean) => void }) {
  return <SwitchRow id="book-for-me" label="Book for me in vAMSYS" on={on} busy={busy} set={set}
    help="wayPoint reads your airport and flights and books when you press Dispatch. vAMSYS's rules don't allow unauthorised automated access, and wayPoint has no approval from them yet, so your account could be affected." />;
}
