import type { LineMark, PlacedSector } from '../../line/geometry.ts';
import { SectorMark } from '../../line/SectorMark.tsx';
import '../line.css';
import { State } from '../State.tsx';

const at = (label: string, frequency: string | null, station?: LineMark['station'], likely = false): PlacedSector => ({ mark: { at: 0, kind: 'sector', label, station }, x: 10, y: 50, words: { x: station ? 42 : 18, y: 34, text: label, anchor: 'start' }, sign: station ? { x: 18, y: 20 } : null, frequency, likely: likely ? 'likely' : null });
const MARKS: [string, PlacedSector][] = [
  ['delivery', at('XEXA Delivery', '121.700', 'delivery')], ['ground', at('XEXA Ground', '121.900', 'ground')], ['tower', at('XEXA Tower', '118.100', 'tower')], ['approach', at('XEXB Approach', '124.200', 'approach')],
  ['control', at('Example Control', '126.700', 'control')], ['likely: known from an outline', at('Example Control', '126.700', 'control', true)], ['its kind is not known: no sign', at('Example Radio', '122.800')], ['no room for the frequency', at('XEXB Approach', null, 'approach')],
];

export default function Scene() {
  return <div className="g-states g-small">{MARKS.map(([name, mark]) => <State key={name} name={name}><svg width="290" height="66"><path className="wl-line__path wl-line__path--ahead" d="M0 50H290" /><SectorMark {...mark} /></svg></State>)}</div>;
}
