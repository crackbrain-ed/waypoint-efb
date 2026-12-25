import { Button } from '../../base/Button.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { Toast } from '../../overlay/Toast.tsx';
import { inWindow } from '../Opens.tsx';

const LONG = 'The flight XAMPLE1 from XEXA to XEXB was taken out of the logbook, with its report and its pictures';
const press = () => {};

export const views = ['none', 'plain', 'action', 'long', 'dialog'];

/** It never goes by itself here. */
export default function Scene({ view = 'none' }: { view?: string }) {
  const text = { none: null, plain: 'Saved', action: 'Removed', long: LONG, dialog: 'Saved' }[view]!;
  return (
    <div style={{ padding: 32 }}>
      <Button kind="quiet" press="example" onPress={press}>The page</Button>
      <Toast text={text} icon={view === 'plain' ? 'check' : undefined} second={view === 'action' ? 'XAMPLE1, XEXA to XEXB' : undefined} close="Dismiss" seconds={1e6} onDismiss={press} action={/action|long/.test(view) ? { text: 'Undo', press: 'undo', onPress: press } : undefined} />
      {view === 'dialog' && <Dialog title="End this flight?" actions={[{ text: 'Keep flying', press: 'keep', main: true, onPress: press }]} onClose={press}>The booking stays.</Dialog>}
    </div>
  );
}

export const check = (view?: string) => (view === 'none' ? [] : inWindow('.wl-toast'));
