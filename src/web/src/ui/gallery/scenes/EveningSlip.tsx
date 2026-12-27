import { useState } from 'react';
import { EveningSlip, type EveningSlipProps } from '../../data/EveningSlip.tsx';
import { apart } from '../apart.ts';
import { broken, EVENING_1, FAST, LATE_DOWN, LONG, SHORT, slip, unknown } from '../slip.ts';
import { State } from '../State.tsx';

type Shown = Omit<EveningSlipProps, 'value' | 'press' | 'onPick'>;
const evening = slip(EVENING_1);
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
  if (pressed !== (['descent', 'empty'].includes(view) ? 0 : 1)) wrong.push(`${pressed} parts are pressed`);
  if (filled !== (['descent', 'empty', 'sum'].includes(view) ? 0 : 1)) wrong.push(`${filled} parts are filled`);
  for (const part of document.querySelectorAll('.wl-evening-slip__part')) for (const word of part.children) { const own = document.createRange(); own.selectNodeContents(word); if (own.getBoundingClientRect().right > part.getBoundingClientRect().right + 1) wrong.push(`"${word.textContent}" touches the next part`); }
  // With the sum or without it, the rule over the parts goes to the right edge: 12 px are the air behind the last one.
  const parts = document.querySelector('.wl-evening-slip__parts')!, last = parts.lastElementChild!.getBoundingClientRect().right;
  if (Math.abs(parts.getBoundingClientRect().right - last - (innerWidth > 700 ? 12 : 0)) > 1) wrong.push('the parts end before the right edge');
  if (view === 'focus' && document.activeElement?.getAttribute('value') !== 'out') wrong.push('Tab does not go from part to part');
  return wrong;
}
