import type { CataloguePage } from '../state.ts';
import { Icon } from './Icon.tsx';
import type { PluginPage } from './PluginField.tsx';
import { useState } from 'react';

/** The keys that are saved while their plugin can't be used, each with the one press that takes it away. Of a key nothing is known here but that it is there. */
export function KeptKeys({ kept, page }: { kept: NonNullable<CataloguePage['kept']>; page: PluginPage }) {
  const [error, setError] = useState<string | null>(null);
  return (
    <section className="wp-conn-group" aria-label="Saved keys">
      {kept.map(({ id, name, label, remove, canChange }) => {
        const mayPress = canChange && !__TABLET__;
        return (
          <div className="wp-field" key={id}>
            <span className="wp-field__label">{name}: {label}</span>
            <p className="wp-field__help">Saved, but this plugin can't be used now.{!mayPress && ' Change this on the PC.'}</p>
            {mayPress && (
              <div className="wp-field__row">
                <button type="button" className="wp-button wp-button--ghost" aria-label={`Remove: ${name}, ${label}`} disabled={page.busy}
                  onClick={() => { setError(null); void page.save(remove, null, setError); }}>Remove</button>
              </div>
            )}
          </div>
        );
      })}
      {error && <p className="wp-field__error" role="alert"><Icon name="mismatch" />{error}</p>}
    </section>
  );
}
