import { LeadValue } from '../../base/LeadValue.tsx';
import { State } from '../State.tsx';

export const views = ['states', 'more', 'long'];

export default function Scene({ view }: { view?: string }) {
  if (view === 'long') {
    return (
      <div className="g-states">
        <State name="a long word"><LeadValue wire="x.route" word figure="XEXA to XEXB by way of XEXC and XEXD" /></State>
        <State name="a long sign"><LeadValue wire="x.fuel" label="Fuel" state="sign" sign="no reading since the aircraft was loaded" /></State>
        <State name="a long label with a tag"><LeadValue wire="x.level" label="Level above the sea as the altimeter shows it" tag={{ text: 'QNH 1013', tone: 'caution' }} figure="14,000" unit="ft" /></State>
      </div>
    );
  }
  if (view === 'more') {
    return (
      <div className="g-states">
        <State name="with a second line"><LeadValue wire="x.level" label="Level" tag={{ text: 'STD' }} figure="FL180" under={{ text: 'plan FL190 here' }} /></State>
        <State name="no reading"><LeadValue wire="x.fuel" label="Fuel" state="sign" sign="no reading" /></State>
        <State name="opens its list"><LeadValue wire="x.togo" label="To go" figure="104" unit="nm" more={{ press: 'example.more', open: false, onPress: () => {} }} /></State>
      </div>
    );
  }
  return (
    <div className="g-states">
      <State name="a figure"><LeadValue wire="x.togo" label="To go" figure="104" unit="nm" /></State>
      <State name="a word"><LeadValue wire="x.step" word figure="Planning" /></State>
      <State name="old"><LeadValue wire="x.togo" label="To go" figure="104" unit="nm" old="2 min old" /></State>
      <State name="with a caution"><LeadValue wire="x.level" label="Level" tag={{ text: 'QNH 1013', tone: 'caution' }} figure="14,000" unit="ft" /></State>
    </div>
  );
}

/** What is long ends in dots inside the window; no other is cut. */
export function check(view?: string): string[] {
  const wrong: string[] = [];
  for (const value of document.querySelectorAll<HTMLElement>('.wl-lead-value')) {
    const right = Math.max(...[value, ...value.querySelectorAll(':not(svg *, .wl-said, .wl-digits__reel, .wl-digits__reel *)')].map((p) => p.getBoundingClientRect().right));
    if (right > innerWidth) wrong.push(`${value.dataset.v} ends at ${Math.round(right)} px`);
    if (view !== 'long') for (const part of value.querySelectorAll('.wl-lead-value__name, .wl-lead-value__word, .wl-lead-value__sign')) if (part.scrollWidth > part.clientWidth + 1) wrong.push(`"${part.textContent}" is cut`);
  }
  return wrong;
}
