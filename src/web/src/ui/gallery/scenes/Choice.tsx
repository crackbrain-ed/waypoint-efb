import { useState } from 'react';
import { Choice, type ChoiceProps } from '../../form/Choice.tsx';
import { State } from '../State.tsx';

const NETWORK: ChoiceProps['options'] = [{ id: 'net', text: 'Online', icon: 'globe' }, { id: 'off', text: 'Offline', icon: 'power' }];
const THEME: ChoiceProps['options'] = [{ id: 'dark', text: 'Dark' }, { id: 'light', text: 'Light' }, { id: 'pc', text: 'As Windows' }];
const LONG: ChoiceProps['options'] = [{ id: 'a', text: 'Twelve signs', icon: 'route-plane' }, { id: 'b', text: 'Second words', icon: 'ticket' }, { id: 'c', text: 'Third choice', icon: 'flight' }];

const PAIR: ChoiceProps['options'] = [{ id: 'a', text: 'MMMMMMMMMMMM' }, { id: 'b', text: 'WWWWWWWWWWWW' }];
export const sizes: [number, number][] = [[360, 800]];
export const views = ['states', 'long', 'closed', 'focus'];
export const keys = { focus: ['Tab', 'ArrowRight'] };

function Live({ options, label, ...more }: Pick<ChoiceProps, 'options' | 'label' | 'small' | 'boxed'>) {
  const [value, setValue] = useState(options[0].id);
  return <Choice options={options} label={label} value={value} press="example" onPick={setValue} {...more} />;
}

export default function Scene({ view }: { view?: string }) {
  if (view === 'focus') return <div className="g-states"><State name="the arrow took the second"><Live options={THEME} label="Theme" /></State></div>;
  const words = { press: 'example', onPick: () => {} };
  if (view === 'long') return <div style={{ padding: 18 }}><State name="the longest there can be"><Live options={LONG} label="Long words" /></State><State name="two with signs"><Live options={[LONG[0], LONG[1]]} label="Two long words" /></State><State name="the widest letters"><Live options={PAIR} label="Wide letters" /></State></div>;
  if (view === 'closed') {
    return (
      <div className="g-states">
        <State name="being saved"><Choice options={THEME} value="light" label="Theme" busy {...words} /></State>
        <State name="being saved, with signs"><Choice options={NETWORK} value="off" label="Network" busy {...words} /></State>
        <State name="being saved, beside boxes"><Choice options={NETWORK} value="off" label="Network" boxed busy {...words} /></State>
        <State name="disabled"><Choice options={NETWORK} value="net" label="Network" disabled {...words} /></State>
        <State name="one can't be had"><Choice options={[THEME[0], THEME[1], { id: 'pc', text: 'As Windows', disabled: true }]} value="dark" label="Theme" {...words} /></State>
        <State name="what is chosen is not known"><Choice options={THEME} value={null} label="Theme" {...words} /></State>
      </div>
    );
  }
  return (
    <div className="g-states">
      <State name="services, each with its sign"><Live options={NETWORK} label="Network" /></State>
      <State name="three words"><Live options={THEME} label="Theme" /></State>
      <State name="as high as the boxes beside it"><Live options={NETWORK} label="Network" boxed /></State>
      <State name="small, beside a name"><Live options={[{ id: 'brief', text: 'Briefing' }, { id: 'metar', text: 'METAR' }]} label="XEXA weather as" small /></State>
    </div>
  );
}

/** Each option is whole inside the frame, and the chosen one differs by more than its colour. */
export function check(view?: string): string[] {
  const wrong: string[] = [];
  for (const group of document.querySelectorAll('.wl-choice')) {
    const box = group.getBoundingClientRect();
    for (const one of group.querySelectorAll<HTMLElement>('[role="radio"]')) {
      const at = one.getBoundingClientRect(), chosen = one.getAttribute('aria-checked') === 'true';
      if (at.left < box.left || at.right > box.right + 0.5 || one.scrollWidth > one.clientWidth + 1) wrong.push(`"${one.textContent}" does not fit`);
      if ((getComputedStyle(one).fontWeight === '700') !== chosen) wrong.push(`"${one.textContent}" is ${chosen ? 'not ' : ''}bold`);
    }
  }
  if (view === 'focus') {
    const at = document.activeElement!;
    if (at.textContent !== 'Light' || at.getAttribute('aria-checked') !== 'true' || getComputedStyle(at).outlineStyle !== 'solid') wrong.push('the arrow did not move and take');
  }
  return wrong;
}
