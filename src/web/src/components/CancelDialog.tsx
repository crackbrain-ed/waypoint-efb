import { Line } from './Banner.tsx';
import { Icon } from './Icon.tsx';
import { Dialog } from './Modal.tsx';
import { Failed, type Answering, type Closing } from './RecoveryDialog.tsx';

/** "Cancel this flight?", in the pattern of 06 frame 5: what stays is said before it is pressed. Placed without a frame. */
export function CancelDialog({ planned, answering, countdown, refused, onKeep, onCancel }: {
  planned: boolean; answering: Answering; onKeep: () => void; onCancel: () => void;
} & Closing) {
  return (
    <Dialog title="Cancel this flight?">
      <div className="wp-dialog__body">
        {countdown && <Line banner={countdown} className="wp-banner" />}
        <p>wayPoint discards this flight and what it recorded. It won't be in Recent flights.</p>
        <ul className="wp-limits">
          <li><Icon name="record" /><span><b>Kept:</b> what you picked and typed on Fly.</span></li>
          <li><Icon name="stopped" /><span><b>Starting stops:</b> no app that still waits is started. What already runs is left alone.</span></li>
          <li><Icon name="info" /><span><b>Stays as it is:</b> a booking, plan or filing already made elsewhere. wayPoint cancels nothing in any other system.</span></li>
          {planned && <li><Icon name="route" /><span>wayPoint won't use that plan or booking for another flight.</span></li>}
        </ul>
        <Failed error={answering.error} />
        <Failed error={refused} />
      </div>
      <div className="wp-dialog__actions">
        <button type="button" className="wp-button" disabled={answering.busy} onClick={onKeep}>Keep the flight</button>
        <button type="button" className="wp-button wp-button--danger" disabled={answering.busy} onClick={onCancel}>Cancel this flight</button>
      </div>
    </Dialog>
  );
}
