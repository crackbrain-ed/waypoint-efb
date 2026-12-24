import { LeadValue } from '../../base/LeadValue.tsx';
import { State } from '../State.tsx';

export const views = ['states', 'more'];

export default function Scene({ view }: { view?: string }) {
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
      <State name="old"><LeadValue wire="x.togo" label="To go" figure="104" unit="nm" state="stale" /></State>
      <State name="with a caution"><LeadValue wire="x.level" label="Level" tag={{ text: 'QNH 1013', tone: 'caution' }} figure="14,000" unit="ft" /></State>
    </div>
  );
}
