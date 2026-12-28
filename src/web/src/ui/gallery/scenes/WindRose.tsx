import { useState } from 'react';
import { WindRose, type RoseLanding } from '../../weather/WindRose.tsx';
import { apart } from '../apart.ts';
import { ROSE, rose, WINDS_AT } from '../measures.ts';
import { State } from '../State.tsx';

const VIEWS: Record<string, [name: string, landings: readonly RoseLanding[], first?: string][]> = {
  sixty: [['the last landings, the newest chosen', ROSE]],
  older: [['an older one chosen, with its wind from the left', ROSE, 'f2']],
  strong: [['up to 40 kt, one stronger, and one without wind', [rose(0, -34, 12, false), rose(1, -20, -31, null), rose(2, 0, 0), rose(3, 4, 7), rose(4, -52, 20), rose(5, -30, -18, false)]]],
  few: [['two of one wind', [rose(0, -6, 8), rose(1, -6, 8)]]],
};
export const views = Object.keys(VIEWS);
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { sixty: [...BOTH, [800, 1280]], older: BOTH, strong: BOTH, few: BOTH.slice(0, 1) };

function Drawn({ landings, first = '' }: { landings: readonly RoseLanding[]; first?: string }) {
  const [value, setValue] = useState(first);
  return <div style={{ width: '100%' }}><WindRose {...WINDS_AT} landings={landings} pick={{ value, press: 'example', onPick: setValue, onOpen: () => {}, open: { text: 'Open this flight', press: 'example' } }} /></div>;
}
export default function Scene({ view = 'sixty' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{VIEWS[view].map(([name, landings, first]) => <State name={name} key={name}><Drawn landings={landings} first={first} /></State>)}</div>;
}

/** Every landing is drawn, and only the chosen one has its air. */
export function check(view = 'sixty'): string[] {
  const wrong = apart(), points = document.querySelectorAll('svg.wl-chart .wl-chart__dot').length, wanted = VIEWS[view].flatMap(([, all]) => all).length, blow = document.querySelectorAll('svg.wl-chart [data-blows]').length;
  if (points !== wanted) wrong.push(`${points} landings, not ${wanted}`);
  if (blow !== 1) wrong.push(`${blow} of them blow`);
  return wrong;
}
