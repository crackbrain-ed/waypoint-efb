import type { HistoryChoice } from '../answer.ts';
import { Dialog } from './Modal.tsx';

/** A new VATSIM ID, or none, over an imported history: whose history it stays is the pilot's to say. */
export function HistoryQuestion({ answer }: { answer: (choice: HistoryChoice | null) => void }) {
  return (
    <Dialog title="You have imported VATSIM history">
      <div className="wp-dialog__body">
        <p>It was read for the VATSIM ID you had. Keep it in your figures, or remove it. Your recorded flights stay either way.</p>
      </div>
      <div className="wp-dialog__actions">
        <button type="button" className="wp-button wp-button--primary" onClick={() => answer('keep')}>Keep it</button>
        <button type="button" className="wp-button wp-button--danger" onClick={() => answer('remove')}>Remove the imported history</button>
        <button type="button" className="wp-button wp-button--ghost" onClick={() => answer(null)}>Don't change the ID</button>
      </div>
    </Dialog>
  );
}
