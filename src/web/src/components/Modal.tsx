import type { ReactNode } from 'react';
import { Icon } from './Icon.tsx';

/** The close button of a sheet; on touch it has the word too. */
export function CloseButton({ label, onClose }: { label: string; onClose: () => void }) {
  return (
    <button type="button" className="wp-button wp-button--ghost wp-button--icon" aria-label={label} onClick={onClose}>
      <Icon name="x" /><span className="wp-only-touch">Close</span>
    </button>
  );
}

const focusOnMount = (title: HTMLHeadingElement | null) => title?.focus();

/** A dialog that only an answer closes: no Esc, no click on the backdrop. */
export function Dialog({ wide, title, children }: { wide?: boolean; title: string; children: ReactNode }) {
  return (
    <>
      <div className="wp-dialog-backdrop" />
      <div className={wide ? 'wp-dialog wp-dialog--wide' : 'wp-dialog'} data-open="" role="dialog" aria-modal="true" aria-labelledby="dialog-title">
        <header className="wp-dialog__header">
          <h2 className="wp-dialog__title" id="dialog-title" tabIndex={-1} ref={focusOnMount}>{title}</h2>
        </header>
        {children}
      </div>
    </>
  );
}
