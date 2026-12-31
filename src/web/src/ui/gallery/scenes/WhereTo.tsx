import { WhereTo } from '../../form/WhereTo.tsx';
import { State } from '../State.tsx';

const words = { before: 'XEXA to', hint: 'where?', label: 'Where to', press: 'example', value: '', onCode: () => {}, onChange: () => {} };
export default function Scene() {
  return (
    <div className="g-states g-states--one">
      <State name="empty"><WhereTo {...words} /></State>
      <State name="with airports to press"><WhereTo {...words} ideas={{ label: 'Example Air flies from here to', codes: ['XEXB', 'XEXC', 'XEXD'], name: (code) => `Fly to ${code}` }} /></State>
      <State name="typed"><WhereTo {...words} value="XE" /></State>
      <State name="without a start"><WhereTo {...words} before="To" /></State>
      <State name="small"><WhereTo {...words} before={undefined} small ideas={{ label: 'Airports around', codes: ['XEXC', 'XEXD'], name: (code) => `Going to ${code}` }} /></State>
    </div>
  );
}
export function check(): string[] {
  return [...document.querySelectorAll('.wl-where-to')].filter((e) => e.getBoundingClientRect().right > innerWidth || e.scrollWidth > e.clientWidth + 1).map(() => 'the field leaves the window');
}
