import { useState } from 'react';
import { EveningSlip, type EveningSlipProps } from '../../data/EveningSlip.tsx';
import { apart } from '../apart.ts';
import { broken, EVENING_1, FAST, LATE_DOWN, LONG, SHORT, slip, unknown } from '../slip.ts';
import { State } from '../State.tsx';

type Shown = Omit<EveningSlipProps, 'value' | 'press' | 'onPick'>;
const evening = slip(EVENING_1);
/** The aircraft at a minute of the first evening. */
const along = (now: number, ground: boolean): Pick<EveningSlipProps, 'moves' | 'now'> => ({
  moves: { at: Array.from({ length: 186 }, (_, i) => i), now, name: 'The minutes of this flight', words: 'Example', press: 'example.move', onPick: () => {} },
  now: { wire: 'example', ground, values: [['Time', '08:10Z'], ['Stage', ground ? 'Taxi out' : 'Cruise'], ['Height', ground ? 'on the ground' : 'about 36,000 ft', 'above sea level'], ['Over the ground', ground ? '14 kt' : '413 kt'], ['Wind', ground ? 'on the ground' : '16 kt ahead, 7 kt from the left', 'told 18 kt ahead'], ['ATC where you were', 'Example Centre']].map(([name, text, under]) => ({ id: name, name, text, ...(under && !ground && { under }), ...((name === 'Height' || name === 'Wind') && { air: true }) })) },
});
const VIEWS: Record<string, [name: string, evening: Shown, pressed?: EveningSlipProps['value']]> = {
  descent: ['a late start of descent stood out: no part is filled', { ...evening, mark: LATE_DOWN }],
  speed: ['the speed at 1,000 ft stood out, and a part is pressed: the mark stays', { ...evening, mark: FAST }, 'out'],
  before: ['nothing stood out: the part farthest from the plan is filled', evening],
  sum: ['the sum is pressed', evening, 'stand'],
  focus: ['a part reached by the keyboard', evening],
  short: ['0:35 h of air time, not high', slip(SHORT)],
  long: ['9:00 h of air time: only the first and the last time have room', slip(LONG)],
  late: ['Dispatch was pressed after the planned off blocks', slip({ plan: [-20, 12, 105, 5], flown: [15, 14, 101, 6] })],
  broken: ['off blocks and a piece of the way are not known', broken()],
  air: ['the aircraft is moved along the evening, with what was so there', { ...evening, mark: LATE_DOWN, ...along(130, false) }],
  ground: ['the aircraft on the ground, and a part that is opened', { ...evening, ...along(70, true), children: <p>Example of what is inside.</p> }, 'out'],
  empty: ['nothing of the evening is known', unknown()],
};
export const views = Object.keys(VIEWS);
export const keys = { focus: ['Tab', 'Tab'] };
export const stillAlike = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]], PC: [number, number][] = [[1280, 800]];
export const kept: Record<string, [number, number][]> = { ...Object.fromEntries(views.map((view) => [view, BOTH])), descent: [[1280, 800], [800, 1280], [390, 844]], sum: PC, focus: PC, late: PC, empty: PC };

export default function Scene({ view = 'descent' }: { view?: string }) {
  const [name, shown, pressed = null] = VIEWS[view], [value, setValue] = useState(pressed);
  return <div style={{ maxWidth: 1160, padding: '8px 24px' }}><State name={name}><div style={{ width: '100%' }}><EveningSlip {...shown} value={value} press="example" onPick={setValue} /></div></State></div>;
}

/** No word on another one, the first and the last time always there, and the right part filled. */
export function check(view = 'descent'): string[] {
  const wrong = apart(), times = [...document.querySelectorAll('[data-moment]')].map((t) => t.getAttribute('data-moment'));
  if (view !== 'empty' && (!times.includes('0') || !times.includes('4'))) wrong.push(`the times of ${times} alone`);
  if (times.includes('2') && !times.includes('1') && view !== 'broken') wrong.push('take-off has its time and off blocks has none');
  const pressed = document.querySelectorAll('.wl-evening-slip__part[aria-pressed="true"]').length, filled = document.querySelectorAll('.wl-evening-slip__chosen').length;
  if (pressed !== (['descent', 'air', 'empty'].includes(view) ? 0 : 1)) wrong.push(`${pressed} parts are pressed`);
  if (filled !== (['descent', 'air', 'empty', 'sum'].includes(view) ? 0 : 1)) wrong.push(`${filled} parts are filled`);
  for (const part of document.querySelectorAll('.wl-evening-slip__part')) for (const word of part.children) { const own = document.createRange(); own.selectNodeContents(word); if (own.getBoundingClientRect().right > part.getBoundingClientRect().right + 1) wrong.push(`"${word.textContent}" touches the next part`); }
  // With the sum or without it, the rule over the parts goes to the right edge: 12 px are the air behind the last one.
  const parts = document.querySelector('.wl-evening-slip__parts')!, last = parts.lastElementChild!.getBoundingClientRect().right;
  if (Math.abs(parts.getBoundingClientRect().right - last - (innerWidth > 700 ? 12 : 0)) > 1) wrong.push('the parts end before the right edge');
  // The aircraft's dot stands on the pilot's rail, and a phone leaves the values of the air out on the ground.
  if (view === 'air' || view === 'ground') {
    const dot = document.querySelector('.wl-evening-slip__now-at')!, rail = document.querySelector('.wl-evening-slip__flown[data-rail]')!.getBoundingClientRect(), at = dot.getBoundingClientRect();
    if (Math.abs((at.top + at.bottom - rail.top - rail.bottom) / 2) > 1) wrong.push('the aircraft is not on the rail');
    const seen = [...document.querySelectorAll<HTMLElement>('.wl-evening-slip__values > *')].filter((v) => v.offsetHeight).length, wanted = view === 'ground' && innerWidth <= 700 ? 4 : 6;
    if (seen !== wanted) wrong.push(`${seen} values are seen, not ${wanted}`);
  }
  if (view === 'focus' && document.activeElement?.getAttribute('value') !== 'out') wrong.push('Tab does not go from part to part');
  return wrong;
}
