import { TextField } from '../../form/TextField.tsx';
import { State } from '../State.tsx';

const LONG = 'This name is not known there. Look at the spelling, or open the page of your account and copy it from there.';
const save = { press: 'example', save: { text: 'Save', name: 'Save: example' }, onSave: () => {} };

export const views = ['states', 'long', 'focus', 'large'];
export const keys = { focus: ['Tab'] };

export default function Scene({ view }: { view?: string }) {
  if (view === 'focus') return <div className="g-states"><State name="reached by the keyboard"><TextField label="Pilot name" hint="Your pilot name" {...save} /></State></div>;
  if (view === 'large') {
    return (
      <div className="g-states">
        <State name="empty"><TextField label="Pilot name" hint="Your pilot name" press="example" large /></State>
        <State name="being saved"><TextField label="Pilot name" value="EXAMPLE" press="example" busy note="Saving" large /></State>
        <State name="refused"><TextField label="Pilot name" value="EXAMPLE" press="example" error={LONG} large /></State>
      </div>
    );
  }
  if (view === 'long') {
    return (
      <div className="g-states">
        <State name="refused, with a long reason"><TextField label="Pilot name" value="EXAMPLE" error={LONG} {...save} /></State>
        <State name="a long value"><TextField label="The name you have in the planner, as it is written there" value="EXAMPLE-PILOT-WITH-A-VERY-LONG-NAME-OF-MANY-LETTERS" {...save} /></State>
      </div>
    );
  }
  return (
    <div className="g-states">
      <State name="empty"><TextField label="Pilot name" hint="Your pilot name" {...save} /></State>
      <State name="saved"><TextField label="Pilot name" value="EXAMPLE" note="Saved" {...save} /></State>
      <State name="being saved"><TextField label="Pilot name" value="EXAMPLE" busy note="Saving" {...save} /></State>
      <State name="a code, refused"><TextField label="Alternate" kind="code" most={4} value="XEX" error="Four letters, like XEXC." press="example" /></State>
      <State name="a secret that is saved"><TextField label="Key" kind="secret" hint="Saved, ends in 42" {...save} /></State>
      <State name="disabled"><TextField label="Pilot name" value="EXAMPLE" disabled {...save} /></State>
    </div>
  );
}
