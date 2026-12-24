import { Progress } from '../../data/Progress.tsx';
import { State } from '../State.tsx';

const GOALS = [['part of the way', 'Twenty soft or good in a row', '4 to go', 16 / 20], ['nearly there', '100 hours', '8 h to go', 0.92], ['nothing yet', 'Ten airports', '10 to go', 0], ['done, and more', 'Fifty flights', 'reached', 1.2],
  ['long words', 'An approach that is stable by 1,000 ft on every one of twenty flights in a row', '19 more flights to go', 0.05]] as const;

export default function Scene() {
  return <div className="g-states">{GOALS.map(([state, name, left, share]) => <State name={state} key={state}><div style={{ width: '100%' }}><Progress name={name} left={left} share={share} /></div></State>)}</div>;
}

export function check(): string[] {
  return [...document.querySelectorAll('.wl-progress')].filter((p) => p.scrollWidth > p.clientWidth || p.querySelector('.wl-progress__share')!.getBoundingClientRect().width > p.clientWidth + 1).map((p) => `"${p.textContent}" is wider than its place`);
}
