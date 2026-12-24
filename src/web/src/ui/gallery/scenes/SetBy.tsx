import { SetBy } from '../../form/SetBy.tsx';
import { State } from '../State.tsx';

const FACTS = [{ value: '142 passengers' }, { value: 'FL250' }, { word: 'alternate', value: 'XEXC' }];
const words = { by: 'Set by Example Air:', press: 'example', onEvents: () => {} };

export default function Scene() {
  return (
    <div className="g-states">
      <State name="with facts"><SetBy {...words} facts={FACTS} events="3 events" /></State>
      <State name="only the link"><SetBy {...words} facts={[]} events="Events" /></State>
      <State name="long"><SetBy {...words} by="Set by Example Air Regional and Charter Services:" facts={[...FACTS, { word: 'aircraft', value: 'Example Twinjet, registration XE-ABC' }, { word: 'fuel', value: '12,400 kg' }]} events="Event at XEXB, 2 more" /></State>
      <State name="markup is only text"><SetBy {...words} facts={[{ value: '<img src=x onerror=alert(1)>' }]} events="Events" /></State>
    </div>
  );
}

/** Nothing of it is a control but the link. */
export function check(): string[] {
  return document.querySelectorAll('.wl-set-by :is(a, button, input, [role], [tabindex])').length === 4 && !document.querySelector('.wl-set-by img') ? [] : ['there is more to press than the link'];
}
