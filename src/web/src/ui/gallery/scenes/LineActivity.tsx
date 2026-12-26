import { LineActivity, type LineActivityProps } from '../../line/LineActivity.tsx';
import '../line.css';
import { AIRLINER } from '../plane.ts';
import { State } from '../State.tsx';

const from = { x: 20, y: 40 }, to = { x: 240, y: 40 }, airports = { from: { x: 20, y: 76 }, to: { x: 260, y: 76 }, lift: 100 };
const STATES: [string, Partial<LineActivityProps> & Pick<LineActivityProps, 'kind'>][] = [
  ['dots run to the stop at work', { kind: 'run' }], ['a ring leaves the stop while the network is asked', { kind: 'ask' }], ['the route, two of its three steps done', { kind: 'route', share: 2 / 3, ...airports }], ['the route, whole', { kind: 'route', share: 1, work: false, ...airports }],
  ['a stop was just done', { kind: 'none', work: false, doneAt: to }], ['nothing is at work: nothing moves', { kind: 'run', work: false }],
];

export default function Scene() {
  return <div className="g-states g-small">{STATES.map(([name, more]) => <State key={name} name={name}><svg width="280" height="84">{more.kind !== 'route' && <path className="wl-line__path wl-line__path--unknown" d="M20 40H280" />}<LineActivity from={from} to={to} drawing={AIRLINER} work {...more} /></svg></State>)}</div>;
}
