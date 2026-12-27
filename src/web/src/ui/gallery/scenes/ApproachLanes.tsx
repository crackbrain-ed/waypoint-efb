import { ApproachLanes, type ApproachLanesProps, type LaneApproach } from '../../data/ApproachLanes.tsx';
import { apart } from '../apart.ts';
import { above, approachAt, approaches, LANES } from '../recorded.ts';
import { State } from '../State.tsx';

const { height, speed, config } = LANES, [last, ...before] = approaches;
const without = (more: Partial<LaneApproach['points'][number]>, from = 0, to = 41) => last.points.map((p, i) => (i >= from && i < to ? { ...p, ...more } : p));
const whole: Partial<ApproachLanesProps> = { height: { ...height, say: above(last) } };
const many = Array.from({ length: 20 }, (_, n) => approachAt(n));
const VIEWS: Record<string, [name: string, shown: LaneApproach[], more?: Partial<ApproachLanesProps>]> = {
  ten: ['the last ten, the newest in white', approaches, whole],
  gaps: ['the newest has a gap and no touchdown speed, and its flaps never moved', [{ ...last, touchdownSpeedKt: null, points: without({ heightFt: null, flaps: null, gearDown: null }, 8, 16).map((p) => ({ ...p, flaps: null })) }, ...before],
    { ...whole, config: { ...config, why: ['Flaps: the value never changed all flight, so it is not drawn.'] } }],
  usual: ['from ten before the newest on they are one band, your usual', many, { ...whole, signs: { ...LANES.signs, band: { key: 'your usual, 19 approaches', far: 'the edge of your usual' } } }],
  one: ['one approach, without a touchdown speed, far off the path; long words', [{ ...last, touchdownSpeedKt: null, points: last.points.map((p) => ({ ...p, heightFt: p.heightFt! + p.distanceNm * 40 })) }],
    { height: { ...height, name: 'Height against a geometric 3 degree path', say: { nm: 0.6, text: 'about 130 ft above the path' } }, config: { ...config, step: (n) => ({ text: `Flap handle position ${n}`, short: `${n}` }), usual: { nm: 7.4, text: 'your usual landing flaps' } } }],
  none: ['before the first one', []],
};
export const views = Object.keys(VIEWS), stillAlike = true;
const phone: [number, number][] = [[390, 844]];
export const kept = { ten: [[1392, 814], ...phone], gaps: phone, usual: phone, one: phone, none: phone };

export default function Scene({ view = 'ten' }: { view?: string }) {
  const [name, shown, more] = VIEWS[view];
  return <div style={{ maxWidth: 848, padding: '16px 24px' }}><State name={name}><div style={{ width: '100%' }}><ApproachLanes {...LANES} {...more} approaches={shown} /></div></State></div>;
}

export function check(view = 'ten'): string[] {
  const wrong = apart(), count = (what: string) => document.querySelectorAll(what).length;
  const lines = count('svg.wl-chart .wl-chart__line'), wanted = { ten: 20, gaps: 9 + 9 + 2, usual: 2, one: 1, none: 0 }[view], reasons = { ten: 0, gaps: 2, usual: 0, one: 1, none: 0 }[view];
  if (lines !== wanted) wrong.push(`${lines} lines, not ${wanted}`);
  if (count('svg.wl-chart:not(.wl-chart__swatch) .wl-approach-lanes__usual') !== (view === 'usual' ? 2 : 0)) wrong.push('the band of the usual');
  if (count('.wl-approach-lanes__why li') !== reasons) wrong.push(`${count('.wl-approach-lanes__why li')} reasons are told, not ${reasons}`);
  return wrong;
}
