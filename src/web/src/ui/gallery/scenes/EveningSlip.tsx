import { useState } from 'react';
import { EveningSlip, type EveningSlipProps } from '../../data/EveningSlip.tsx';
import { apart } from '../apart.ts';
import { broken, EVENING_1, FAST, HOP, LATE_DOWN, LONG, SHORT, slip, stopped, unknown, USUAL } from '../slip.ts';
import { State } from '../State.tsx';

type Shown = Omit<EveningSlipProps, 'value' | 'press' | 'onPick'>;
const evening = slip(EVENING_1);
/** The aircraft at a minute of the first evening. */
const along = (now: number, ground: boolean, stage = ground ? 'Taxi out' : 'Cruise'): Pick<EveningSlipProps, 'moves' | 'now'> => ({
  moves: { at: Array.from({ length: 186 }, (_, i) => i), now, name: 'The minutes of this flight', words: 'Example', press: 'example.move', onPick: () => {} },
  now: { wire: 'example', wind: null, values: [['Time', '08:10Z'], ['Stage', stage], ['Height', ground ? 'on the ground' : 'about 36,000 ft', 'above sea level'], ['Over the ground', ground ? '14 kt' : '413 kt'], ['Wind', ground ? 'on the ground' : '16 kt ahead, 7 kt from the left', 'told 18 kt ahead'], ['ATC where you were', 'Example Centre']].map(([name, text, under]) => ({ id: name, name, text, ...(under && !ground && { under }) })) },
});
const VIEWS: Record<string, [name: string, evening: Shown, pressed?: EveningSlipProps['value']]> = {
  descent: ['a late start of descent stood out: no part is filled', { ...evening, here: null, mark: LATE_DOWN }],
  speed: ['the speed at 1,000 ft stood out, and a part is pressed: the mark stays', { ...evening, mark: FAST }, 'out'],
  before: ['nothing stood out: the part the aircraft is in is filled', evening],
  sum: ['the sum is pressed', evening, 'stand'],
  focus: ['a part reached by the keyboard', evening],
  short: ['0:35 h of air time, not high', slip(SHORT)],
  long: ['9:00 h of air time: only the first and the last time have room', slip(LONG)],
  late: ['Dispatch was pressed after the planned off blocks', slip({ plan: [-20, 12, 105, 5], flown: [15, 14, 101, 6] })],
  broken: ['off blocks and a piece of the way are not known', broken()],
  air: ['the aircraft on the way', { ...evening, here: 'air', mark: LATE_DOWN, ...along(130, false) }],
  ground: ['on the ground, with a part opened', { ...evening, ...along(70, true), children: null }, 'out'],
  usual: ['a taxi too short for its words', { ...slip(USUAL), ...along(147, false), here: 'air' }],
  hop: ['a short flight, in the taxi in', { ...slip(HOP), ...along(93, true, 'Taxi in'), here: 'in', children: null }, 'in'],
  stopped: ['the flight was stopped in the air', { ...stopped(), ...along(120, false) }],
  empty: ['nothing of the evening is known', unknown()],
};
export const views = Object.keys(VIEWS);
export const keys = { focus: ['Tab', 'Tab'] };
export const stillAlike = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]], PC: [number, number][] = [[1280, 800]];
export const kept: Record<string, [number, number][]> = { ...Object.fromEntries(views.map((view) => [view, BOTH])), descent: [[1280, 800], [800, 1280], [390, 844]], sum: PC, focus: PC, late: PC, empty: PC };

export default function Scene({ view = 'descent' }: { view?: string }) {
  const [name, shown, pressed = null] = VIEWS[view], [value, setValue] = useState(pressed);
  return <div style={{ maxWidth: 1160, maxHeight: '100vh', overflowY: 'auto', padding: '8px 24px' }}><State name={name}><div style={{ width: '100%' }}><EveningSlip {...shown} here={value ?? shown.here} value={value} press="example" onPick={setValue} /></div></State></div>;
}

/** No word on another one, the first and the last time always there, and the right part marked. */
export function check(view = 'descent'): string[] {
  const wrong = apart(), times = [...document.querySelectorAll('[data-moment]')].map((t) => t.getAttribute('data-moment'));
  if (view !== 'empty' && (!times.includes('0') || times.includes('4') === (view === 'stopped'))) wrong.push(`the times of ${times} alone`);
  const pressed = document.querySelectorAll('.wl-evening-slip__part[aria-pressed="true"]').length, marked = document.querySelectorAll('.wl-evening-slip__cell[data-on]').length;
  if (pressed !== (['descent', 'empty'].includes(view) ? 0 : 1)) wrong.push(`${pressed} parts are pressed`);
  if (marked !== (['descent', 'empty', 'sum'].includes(view) ? 0 : 1)) wrong.push(`${marked} parts are marked`);
  const own = document.createRange(), words = [...document.querySelectorAll('.wl-evening-slip__part')].flatMap((part) => [...part.querySelectorAll('.wl-evening-slip__name, .wl-evening-slip__figure')].map((word) => { own.selectNodeContents(word); return { part, text: word.textContent, at: own.getBoundingClientRect() }; }));
  const room = document.querySelector('.wl-evening-slip__band, .wl-evening-slip__parts')!.getBoundingClientRect();
  for (const [i, a] of words.entries()) {
    const holds = a.part.getBoundingClientRect(), over = a.part.getAttribute('data-look') === 'cell' ? 0 : 6;
    if (a.at.right > holds.right + over || a.at.left < holds.left - over || a.at.right > room.right + 1) wrong.push(`"${a.text}" stands outside of its part`);
    for (const b of words.slice(i + 1)) if (a.part !== b.part && a.at.right > b.at.left - 4 && b.at.right > a.at.left - 4 && a.at.bottom > b.at.top + 1 && b.at.bottom > a.at.top + 1) wrong.push(`"${a.text}" and "${b.text}" touch`);
  }
  // The aircraft's dot stands on the pilot's rail.
  if (view === 'air' || view === 'ground') {
    const dot = document.querySelector('.wl-evening-slip__now-at')!, rail = document.querySelector('.wl-evening-slip__flown[data-rail]')!.getBoundingClientRect(), at = dot.getBoundingClientRect();
    if (Math.abs((at.top + at.bottom - rail.top - rail.bottom) / 2) > 1) wrong.push('the aircraft is not on the rail');

  }
  // The keys were pressed in a wide window; the list of a narrow one goes from top to bottom.
  if (view === 'focus' && innerWidth > 750 && document.activeElement?.getAttribute('value') !== 'out') wrong.push('Tab does not go from part to part');
  const rows = [...document.querySelectorAll<HTMLButtonElement>('.wl-evening-slip__parts button')], tops = rows.map((b) => b.getBoundingClientRect().top);
  if (rows.some((b, i) => b.tabIndex !== 0 || (i > 0 && tops[i] <= tops[i - 1])) || (rows.length > 0 && !['before', 'out', 'air', 'in', 'stand'].join().startsWith(rows.map((b) => b.value).join()))) wrong.push('Tab does not go down the list');
  return wrong;
}
