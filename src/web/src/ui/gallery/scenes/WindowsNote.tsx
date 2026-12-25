import { WindowsNote } from '../../data/WindowsNote.tsx';
import { State } from '../State.tsx';

const one = { app: 'wayPoint', title: 'Flight done · XAMPLE1', body: 'Landing 182 ft/min, flight time 2 h 31 min.', when: '22:19', buttons: ['Open debrief'], label: 'Windows notification' };

export default function Scene() {
  return (
    <div className="g-states">
      <State name="one button"><WindowsNote {...one} /></State>
      <State name="two buttons"><WindowsNote {...one} title="Connecting in 10 s" buttons={['Stop', 'Open wayPoint']} /></State>
    </div>
  );
}
