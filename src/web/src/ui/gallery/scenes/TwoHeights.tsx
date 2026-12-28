import { TwoHeights, type HeightPoint, type TwoHeightsProps } from '../../data/TwoHeights.tsx';
import { apart } from '../apart.ts';
import { State } from '../State.tsx';

/** Up, along and down again in so many minutes, a point for each. */
const flown = (minutes: number, feet: number, without: readonly number[] = []): HeightPoint[] => Array.from({ length: minutes + 1 }, (_, i) => i).filter((i) => !without.includes(i))
  .map((i) => ({ minute: i - minutes, feet: Math.round(feet * Math.min(1, i / 20, (minutes - i) / 25)), gap: without.includes(i - 1) }));
const BREAK = Array.from({ length: 14 }, (_, i) => 40 + i);
const drawing = (own: HeightPoint[], other: HeightPoint[], from: number): TwoHeightsProps => ({
  label: 'The heights of both flights, by the time to the landing.', head: ['Flight', 'Begins', 'Highest'], scale: { from, low: 0, high: 40000 },
  own: { name: '22 Dec 2026', points: own, cells: ['1:41 h before the landing', 'about 36,000 ft'] }, other: { name: '7 Dec 2026', points: other, cells: ['1:52 h before the landing', 'about 34,000 ft'] },
  heights: [0, 10, 20, 30, 40].map((k) => ({ at: k * 1000, text: k ? `${k},000 ft` : '0 ft' })), times: [{ at: 0, text: 'landing' }, { at: -30, text: '30 min before' }, { at: -60, text: '1 h before' }, { at: -90, text: '90 min before' }],
});
const VIEWS: Record<string, [name: string, props: TwoHeightsProps][]> = {
  both: [['two flights', drawing(flown(101, 36000), flown(112, 34000), -112)]],
  breaks: [['a break in each, and one point alone', drawing(flown(101, 36000, BREAK), flown(112, 34000, [...BREAK, 55, 56, 57]), -112)]],
  one: [['one has no height', drawing(flown(101, 36000), [], -101)], ['neither', { ...drawing([], [], -1), empty: 'Neither height can be drawn.' }]],
};
export const views = Object.keys(VIEWS), stillAlike = true;
export const kept: [number, number][] = [[1280, 800], [390, 844]];
export default function Scene({ view = 'both' }: { view?: string }) {
  return <div style={{ maxWidth: 1160, padding: '8px 18px' }}>{VIEWS[view].map(([name, props]) => <State name={name} key={name}><div style={{ width: '100%' }}><TwoHeights {...props} /></div></State>)}</div>;
}

export const check = (): string[] => apart();
