import { HowMeasured } from '../../data/HowMeasured.tsx';
import { State } from '../State.tsx';

const words = { source: 'Source', age: 'Age', method: 'Method' };
const measure = { source: "wayPoint's own recordings of your flights", method: 'The highest G from just before the main wheels touch to 2 seconds after. Your last 10 flights that have the value, as their middle.' };

export const views = ['closed', 'open'], stillAlike = true;
export const kept: [number, number][] = [[1392, 814], [390, 844]];
export const keys = { open: ['Tab', 'Enter'] };

export default function Scene() {
  return (
    <div className="g-states">
      <State name="how measured"><HowMeasured label="How measured" title="Your form" measure={{ ...measure, age: 'The last flight is 2 days old', stale: true, footer: 'Only your own flights, never compared with other pilots.' }} words={words} close="Close" press="example" /></State>
      <State name="how scored, without an age"><HowMeasured label="How scored" title="Landing score" measure={measure} words={words} close="Close" press="example" /></State>
    </div>
  );
}

export function check(view = 'closed'): string[] {
  const open = [...document.querySelectorAll('.wl-how-measured__sheet')].filter((s) => s.checkVisibility()).length;
  return open === (view === 'open' ? 1 : 0) ? [] : [`${open} are open`];
}
