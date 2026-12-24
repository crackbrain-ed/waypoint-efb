import { GateDots, type Gate } from '../../data/GateDots.tsx';
import { landings } from '../recorded.ts';
import { apart } from '../apart.ts';
import { State } from '../State.tsx';

const G1000: Gate[] = landings.map((_, i) => (i === 11 ? 'none' : [2, 7, 14].includes(i) ? 'not' : 'yes')), G500: Gate[] = landings.map((_, i) => (i === 11 ? 'none' : i === 14 ? 'not' : 'yes'));
const WORDS = { yes: 'stable', not: 'not yet', none: 'not recorded' };
const rows = (from: number, long = '') => [{ id: '1000', name: `1,000 ft${long}`, short: '1,000', values: G1000.slice(from) }, { id: '500', name: `500 ft${long}`, short: '500', values: G500.slice(from) }];
const frame = { label: ([high, low]: readonly { stable: number; of: number }[]) => `Stable at 1,000 ft on ${high.stable} of ${high.of}, at 500 ft on ${low.stable} of ${low.of}`, head: 'Flight', words: WORDS, empty: 'Your first approach shows here.' };

export default function Scene() {
  return (
    <div style={{ display: 'grid', gap: 20, maxWidth: 1160, padding: 24 }}>
      <State name="the last 20, ten on a phone; one was not recorded"><div style={{ width: '100%' }}><GateDots {...frame} flights={landings} rows={rows(0)} /></div></State>
      <State name="with the newest in white, and long names"><div style={{ width: '100%' }}><GateDots {...frame} flights={landings} rows={rows(0, ' above the airport')} newest="your last flight" /></div></State>
      <State name="one flight"><div style={{ width: '100%' }}><GateDots {...frame} flights={landings.slice(19)} rows={rows(19)} /></div></State>
      <State name="none"><GateDots {...frame} flights={[]} rows={rows(20)} /></State>
    </div>
  );
}

export function check(): string[] {
  const wrong = apart(), many = document.querySelector('svg.wl-chart')!.querySelectorAll('circle').length;
  if (many !== (innerWidth <= 560 ? 20 : 40)) wrong.push(`${many} points`);
  const said = document.querySelector('[role="img"]')!.getAttribute('aria-label'), right = innerWidth <= 560 ? 'Stable at 1,000 ft on 8 of 9, at 500 ft on 8 of 9' : 'Stable at 1,000 ft on 16 of 19, at 500 ft on 18 of 19';
  if (said !== right) wrong.push(`the name says "${said}"`);
  return wrong;
}
