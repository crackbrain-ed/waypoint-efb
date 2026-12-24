import { useState } from 'react';
import { Switch } from '../../form/Switch.tsx';
import { State } from '../State.tsx';

const LONG = "The chart app did not take the change. It is as it was before, so try it again when the app has started.";

export const views = ['states', 'focus'];
export const keys = { focus: ['Tab', ' '] };

function Live() {
  const [on, setOn] = useState(false);
  return <Switch on={on} label="Press it" press="example" onPress={setOn} />;
}

export default function Scene({ view }: { view?: string }) {
  if (view === 'focus') return <div className="g-states"><State name="reached and turned on by the keyboard"><Live /></State></div>;
  const words = { press: 'example', label: 'An example', onPress: () => {} };
  return (
    <div className="g-states">
      <State name="on"><Switch on {...words} /></State>
      <State name="off"><Switch on={false} {...words} /></State>
      <State name="being saved"><Switch on busy note="Saving" {...words} /></State>
      <State name="disabled"><div className="g-row"><Switch on disabled {...words} /><Switch on={false} disabled {...words} /></div></State>
      <State name="only read here"><Switch on disabled note="Change this on the PC" {...words} /></State>
      <State name="refused, with a long reason"><Switch on={false} note={LONG} {...words} /></State>
      <State name="press it"><Live /></State>
    </div>
  );
}

export function check(view?: string): string[] {
  if (view !== 'focus') return [];
  const one = document.querySelector('.wl-switch')!, wrong: string[] = [];
  if (one.getAttribute('aria-checked') !== 'true') wrong.push('Space did not turn it on');
  if (document.activeElement !== one || getComputedStyle(one).outlineStyle !== 'solid') wrong.push('no ring for the keyboard');
  return wrong;
}
