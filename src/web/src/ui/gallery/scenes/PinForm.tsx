import { PinForm } from '../../form/PinForm.tsx';
import { State } from '../State.tsx';

const fields = [{ id: 'new', label: 'New PIN', help: '4 to 8 digits.' }, { id: 'repeat', label: 'Repeat the PIN' }], now = { id: 'current', label: 'Current PIN' };
const words = { press: 'example', text: 'Save', keys: { label: 'Keys for the PIN', clear: 'Clear', back: 'Delete' }, onDone: () => {} };

export const views = ['states', 'change'];

export default function Scene({ view }: { view?: string }) {
  return (
    <div className="g-states">
      {view === 'change' ? <State name="all three, refused at one"><PinForm {...words} fields={[now, ...fields]} wrong={{ field: 0, text: 'Wrong PIN.' }} /></State> : (
        <>
          <State name="two that differ"><PinForm {...words} fields={fields} wrong={{ field: 1, text: 'The two PINs are different.' }} /></State>
          <State name="wait"><PinForm {...words} fields={[now]} text="Remove PIN" waits="Wait 30 s, then try again." /></State>
          <State name="being saved"><PinForm {...words} fields={[now]} text="Remove PIN" busy /></State>
        </>
      )}
    </div>
  );
}
