export const BAD_PIN = 'Use 4 to 8 digits.';
export const DIFFERENT = 'The two PINs are different.';

export const isPin = (typed: string) => /^[0-9]{4,8}$/.test(typed);

/** What is wrong with a new PIN and its repeat, if anything, and the field it belongs to. */
export function checkNew(pin: string, repeat: string): { field: 'pin' | 'repeat'; text: string } | null {
  if (!isPin(pin)) return { field: 'pin', text: BAD_PIN };
  if (pin !== repeat) return { field: 'repeat', text: DIFFERENT };
  return null;
}

// By shape, not by class: the page and its tests can hold two copies of the module.
export const wordsOf = (e: unknown) => (e instanceof Error ? e.message : "wayPoint isn't answering");
export const codeOf = (e: unknown) => (e as { code?: string } | null)?.code ?? '';
export const waitOf = (e: unknown) => (e as { waitSeconds?: number } | null)?.waitSeconds ?? 0;

/** One hidden-digits field with its label and the error under it. */
export function PinField({ id, label, help, value, error, disabled, onChange, onEnter }: {
  id: string; label: string; help?: string; value: string; error?: string | null; disabled?: boolean; onChange: (v: string) => void; onEnter?: () => void;
}) {
  return (
    <div className="wp-field">
      <label className="wp-field__label" htmlFor={id}>{label}</label>
      <input className="wp-input" id={id} type="password" inputMode="numeric" maxLength={8} autoComplete="off" value={value} disabled={disabled}
        aria-invalid={error ? true : undefined} aria-describedby={[help && `${id}-help`, error && `${id}-error`].filter(Boolean).join(' ') || undefined}
        onChange={(e) => onChange(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') onEnter?.(); }} />
      {help && <p className="wp-field__help" id={`${id}-help`}>{help}</p>}
      {error && <p className="wp-field__error" id={`${id}-error`}>{error}</p>}
    </div>
  );
}
