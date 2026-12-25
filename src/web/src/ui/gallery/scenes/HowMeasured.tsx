import { HowMeasured } from '../../data/HowMeasured.tsx';
import { inWindow, Opens } from '../Opens.tsx';
import { State } from '../State.tsx';

const words = { source: 'Source', age: 'Age', method: 'Method' };
const measure = { source: "wayPoint's own recordings of your flights", method: 'The highest G from just before the main wheels touch to 2 seconds after. Your last 10 flights that have the value, as their middle.' };

export const views = ['closed', 'open'], stillAlike = true;
export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene({ view = 'closed' }: { view?: string }) {
  return (
    <div className="g-states">
      <State name="how measured"><Opens now={view === 'open'}><HowMeasured label="How measured" title="Your form" measure={{ ...measure, age: 'The last flight is 2 days old', stale: true, footer: 'Only your own flights, never compared with other pilots.' }} words={words} close="Close" press="example" /></Opens></State>
      <State name="how scored, without an age"><HowMeasured label="How scored" title="Landing score" measure={measure} words={words} close="Close" press="example" /></State>
    </div>
  );
}

export function check(view = 'closed'): string[] {
  return view === 'open' ? inWindow(innerWidth <= 700 ? '.wl-bottom-sheet' : '.wl-popover') : [];
}
