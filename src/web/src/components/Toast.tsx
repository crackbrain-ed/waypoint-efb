import { Icon } from './Icon.tsx';

/** No icon where the title says it all, as "Copied" does. */
export interface ToastText { title: string; body: string; icon?: string }

export function Toast({ toast, onDismiss }: { toast: ToastText | null; onDismiss: () => void }) {
  if (!toast) return null;
  return (
    <div className="wp-toast-viewport">
      <div className="wp-toast" data-tone="ok" role="status">
        {toast.icon && <span className="wp-toast__icon"><Icon name={toast.icon} size="md" /></span>}
        <div className="wp-toast__content">
          <p className="wp-toast__title">{toast.title}</p>
          {toast.body && <p className="wp-toast__body">{toast.body}</p>}
        </div>
        <button type="button" className="wp-button wp-button--icon wp-button--ghost wp-button--sm wp-toast__close" aria-label="Dismiss"
          onClick={onDismiss}>
          <Icon name="x" />
        </button>
      </div>
    </div>
  );
}
