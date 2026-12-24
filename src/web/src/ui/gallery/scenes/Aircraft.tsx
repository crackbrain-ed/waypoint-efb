import { Aircraft, type AircraftProps } from '../../line/Aircraft.tsx';
import { PLANE } from '../plane.ts';
import '../line.css';
import { State } from '../State.tsx';

const at: AircraftProps = { drawing: PLANE, length: 128, x: 84, y: 54, pitch: 0, gear: false };
const STATES: [string, Partial<AircraftProps>][] = [
  ['in cruise, 2.5 degrees up', { pitch: 2.5 }], ['just after lift-off, 8 degrees up', { pitch: 8 }], ['in the descent, 1 degree down', { pitch: -1 }], ['on the ground, on its wheels', { gear: true, grounded: 1 }],
  ['a pitch no airliner has is held at 12 up', { pitch: 70 }], ['and at 5 down', { pitch: -70 }], ["can't be placed: dim", { dim: true }], ['a type nobody knows: the plain plane', { drawing: null }], ['the plain plane on its wheels', { drawing: null, gear: true, grounded: 1 }],
];

export default function Scene() {
  return <div className="g-states g-small g-narrow">{STATES.map(([name, more]) => <State key={name} name={name}><svg width="168" height="84"><path className="wl-line__path wl-line__path--ahead" d="M0 54H168" /><Aircraft {...at} {...more} /></svg></State>)}</div>;
}
