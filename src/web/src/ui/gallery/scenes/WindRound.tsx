import { WindRound } from '../../weather/WindRound.tsx';
import { State } from '../State.tsx';

const WINDS: [string, { along: number; across: number } | null][] = [['17 kt behind, 10 from the right', { along: 17, across: -10 }], ['16 kt ahead', { along: -16, across: 0 }], ['40 kt from the left', { along: 0, across: 40 }], ['5 kt ahead, 4 from the left', { along: -5, across: 4 }], ['on the ground, or not known', null]];
/** By direction and by strength, and without a wind. */
export default function Scene() {
  return <div className="g-states"><State name="The way flown is up"><div className="g-row">{WINDS.map(([name, wind]) => <div key={name}><WindRound wind={wind} />{name}</div>)}</div></State></div>;
}
export function check(): string[] {
  const n = document.querySelectorAll('[data-blows]').length;
  return n === 4 ? [] : [`${n} of them blow`];
}
