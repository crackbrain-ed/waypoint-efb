import { Button } from '../../base/Button.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { Toast } from '../../overlay/Toast.tsx';
import { inWindow } from '../Opens.tsx';
import Cruise from './cruise.tsx';
import Stages from './stages.tsx';

const LONG = 'The flight XAMPLE1 from XEXA to XEXB was taken out of the logbook, with its report and its pictures';
const press = () => {};

export const views = ['none', 'plain', 'action', 'long', 'dialog', 'landing', 'descent'];

/** The two alerts that say their text too, over the page they come on. */
const ALERTS: Record<string, { title: string; body: string }> = {
  landing: { title: 'Your landing', body: "Landing rate 1,182 ft/min. wayPoint can't tell the G." },
  descent: { title: 'Top of descent in 5 min', body: 'By your plan and your speed now, about 14:32Z.' },
};

/** It never goes by itself here. */
export default function Scene({ view = 'none' }: { view?: string }) {
  const told = ALERTS[view];
  if (told) return <>{view === 'landing' ? <Stages view="taxiIn" /> : <Cruise view="flying" />}<Toast text={told.title} icon="bell" second={told.body} lasting close="Dismiss" seconds={1e6} onDismiss={press} /></>;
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
