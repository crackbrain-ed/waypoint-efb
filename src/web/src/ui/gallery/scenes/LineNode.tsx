import { lastLine, type LineStop, type NodeState, type PlacedStop } from '../../line/geometry.ts';
import { LineNode } from '../../line/LineNode.tsx';
import '../line.css';
import { WORDS } from '../flight.ts';
import { State } from '../State.tsx';

const at = (state: NodeState, more: Partial<LineStop> = {}, place: Partial<PlacedStop> = {}): PlacedStop => {
  const stop: LineStop = { id: 'start', at: 0, icon: 'power', label: 'Start', note: '4 apps', state, ...more };
  return { stop, last: lastLine(stop, WORDS), x: 84, y: 60, look: 'full', wordsX: 84, wordY: 98, timeY: 116, ...place };
};
const STATES: [string, PlacedStop][] = [
  ['still to come', at('ahead')], ['here', at('at')], ['done', at('done')], ['at work', at('working', { note: '2 of 4' })], ['your turn', at('turn', { note: null })], ['failed', at('failed', { note: null })], ['skipped', at('skipped')],
  ['its words over the line', at('ahead', { icon: 'stage-cruise', label: 'Top of climb', time: '10:19Z' }, { wordY: 20, timeY: 37 })], ['no room for its words: a point', at('ahead', {}, { look: 'dot' })], ['the aircraft stands on it: its words', at('done', {}, { look: 'words' })], ['here, under the aircraft: its sign beside its words', at('at', { icon: 'stand', label: 'At the gate', note: null }, { look: 'words', signX: 28 })],
];

export default function Scene() {
  return <div className="g-states g-small g-narrow">{STATES.map(([name, stop]) => <State key={name} name={name}><svg width="168" height="124"><LineNode {...stop} /></svg></State>)}</div>;
}
