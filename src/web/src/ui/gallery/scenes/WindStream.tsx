import { EveningSlip, type EveningSlipProps, type SlipStream } from '../../data/EveningSlip.tsx';
import { WindStream } from '../../weather/WindStream.tsx';
import { apart } from '../apart.ts';
import { AHEAD, EVENING_1, HOLE, LATE_DOWN, slip } from '../slip.ts';
import { State } from '../State.tsx';

const LEVEL = (kt: number, to = 150) => [{ x: 4, y: 40, kt }, { x: to, y: 40, kt }];
const UP = Array.from({ length: 25 }, (_, i) => { const t = i / 24; return { x: 4 + t * 90, y: 170 - 130 * t * t * (3 - 2 * t), kt: -8 - 12 * t }; });
const Drawn = ({ ways, high = 80, ground = 80 }: { ways: Parameters<typeof WindStream>[0]['ways']; high?: number; ground?: number }) => <svg width="154" height={high} aria-hidden="true"><WindStream ways={ways} ground={ground} narrow={false} /></svg>;
/** An evening in its wind, with the aircraft at a minute of it. */
const evening = (now: number, stream: SlipStream, wind: { along: number; across: number } | null, more: Partial<EveningSlipProps> = {}): Omit<EveningSlipProps, 'value' | 'press' | 'onPick'> => ({
  ...slip(EVENING_1), here: 'air', ...more, stream, moves: { at: Array.from({ length: 186 }, (_, i) => i), now, name: 'The minutes of this flight', words: 'Example', press: 'example.move', onPick: () => {} },
  now: { wire: 'example', ground: false, wind, values: [['Time', '08:10Z'], ['Stage', 'Cruise'], ['Wind', wind ? `${Math.abs(wind.along)} kt ${wind.along < 0 ? 'ahead' : 'behind'}, ${Math.abs(wind.across)} kt from the ${wind.across < 0 ? 'right' : 'left'}` : 'not known', wind && wind.along > 0 ? 'told 64 kt behind' : 'told 18 kt ahead'], ['ATC where you were', wind ? 'Example Centre' : 'none online']].map(([name, text, under]) => ({ id: name, name, text, under })) },
});
const EVENINGS: Record<string, [string, ReturnType<typeof evening>]> = {
  way: ['from ahead, with rough air', evening(103, AHEAD, { along: -16, across: 7 }, { mark: LATE_DOWN })],
  strong: ['70 kt from behind', evening(130, { ...AHEAD, wind: AHEAD.wind.map(({ at, kt }) => ({ at, kt: Math.round(kt! * -4.4) })), most: { at: 98.2, text: '70 kt behind at most', short: '70 kt behind' }, said: 'The wind along the way was 70 kt behind at most. Rough air was told and came.' }, { along: 70, across: -20 })],
  open: ['from behind, and not known everywhere', evening(130, HOLE, null)],
};
export const views = ['alone', ...Object.keys(EVENINGS)];
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { alone: BOTH, way: [...BOTH, [800, 1280]], strong: BOTH, open: BOTH };

/** By strength, by direction, on a climb, with a piece that is not known, and around the line of a flight. */
export default function Scene({ view = 'alone' }: { view?: string }) {
  if (view in EVENINGS) return <div style={{ maxWidth: 1160, maxHeight: '100vh', overflowY: 'auto', padding: '8px 24px' }}><State name={EVENINGS[view][0]}><div style={{ width: '100%' }}><EveningSlip {...EVENINGS[view][1]} value={null} press="example" onPick={() => {}} /></div></State></div>;
  return (
    <div className="g-states">
      <State name="From behind: none under 2 kt, then wider, longer and quicker"><div className="g-row">{[1, 4, 12, 26].map((kt) => <Drawn ways={[LEVEL(kt)]} key={kt} />)}</div></State>
      <State name="From ahead"><div className="g-row">{[-12, -26].map((kt) => <Drawn ways={[LEVEL(kt)]} key={kt} />)}</div></State>
      <State name="On a climb, and open where it is not known"><div className="g-row"><Drawn ways={[UP]} high={180} ground={170} /><Drawn ways={[LEVEL(16, 50), [{ x: 100, y: 40, kt: 16 }, { x: 150, y: 40, kt: 8 }]]} /></div></State>
    </div>
  );
}
export function check(view = 'alone'): string[] {
  const bands = document.querySelectorAll('.wl-wind-stream__band').length, empty = [...document.querySelectorAll('svg .wl-wind-stream')].filter((s) => !s.childElementCount).length;
  const wrong = view === 'alone' ? [] : apart();
  if (bands !== (view === 'alone' ? 8 : 1) || empty !== (view === 'alone' ? 1 : 0)) wrong.push(`${bands} bands, ${empty} without a streak`);
  return wrong;
}
