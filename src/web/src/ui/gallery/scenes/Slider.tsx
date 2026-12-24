import { useState, type ReactNode } from 'react';
import { Slider, type SliderProps } from '../../form/Slider.tsx';
import { State } from '../State.tsx';

export const views = ['states', 'focus'];
export const keys = { focus: ['Tab', 'ArrowRight', 'ArrowRight', 'End', 'ArrowLeft'] };

const words = { press: 'example', unit: '%', onSet: () => {} };
/** As wide as there is room, as in a row of Settings. */
const Place = ({ children }: { children: ReactNode }) => <div style={{ width: 0, minWidth: '100%' }}>{children}</div>;
function Live({ from, ...more }: { from: number } & Partial<SliderProps>) {
  const [value, setValue] = useState(from), [set, setSet] = useState(from);
  return <Place><Slider label="Boxes and lists, solid" min={70} max={100} step={5} value={value} {...words} onMove={setValue} onSet={setSet} {...more} /><p data-set>{`let go at ${set}`}</p></Place>;
}

export default function Scene({ view }: { view?: string }) {
  if (view === 'focus') return <div className="g-states"><State name="moved by the keyboard: twice right, End, left"><Live from={70} /></State></div>;
  const still = { ...words, onMove: () => {}, min: 10, max: 60, label: 'Picture shows through' };
  return (
    <div className="g-states">
      <State name="in the middle"><Live from={85} /></State>
      <State name="lowest"><Place><Slider value={10} {...still} /></Place></State>
      <State name="at its limit"><Place><Slider value={60} {...still} /></Place></State>
      <State name="being saved"><Place><Slider value={35} busy {...still} /></Place></State>
      <State name="disabled"><Place><Slider value={35} disabled {...still} /></Place></State>
      <State name="no unit"><Place><Slider value={35} {...still} unit={undefined} /></Place></State>
    </div>
  );
}

export function check(view?: string): string[] {
  const wrong: string[] = [];
  for (const one of document.querySelectorAll('.wl-slider')) if (one.scrollWidth > one.clientWidth + 1) wrong.push('the slider is wider than its place');
  if (view === 'focus') {
    const said = [document.querySelector('.wl-slider__value')!.textContent, document.querySelector('[data-set]')!.textContent].join();
    if (said !== '95 %,let go at 95') wrong.push(`the keys gave ${said}`);
  }
  return wrong;
}
