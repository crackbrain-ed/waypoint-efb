import { UsualStrip, type UsualRow } from '../../data/UsualStrip.tsx';
import { farRows, FEW_NOTE, narrowRows, STRIP, usualRows } from '../measures.ts';
import { State } from '../State.tsx';

const alike = usualRows(12).map((r): UsualRow => ({ ...r, before: r.before.map(() => r.value!), usual: { from: r.value!, to: r.value! }, outside: false }));
const VIEWS: Record<string, [name: string, rows: UsualRow[], note?: string]> = {
  usual: ['three values outside their usual', usualRows(20)],
  few: ['three flights before this one: only ticks', usualRows(3), FEW_NOTE],
  alone: ['one flight before this one, none, and one that can\'t be told', [{ ...usualRows(1)[0] }, { ...usualRows(1)[1], before: [] }, { ...usualRows(1)[2], figure: "can't tell", value: null }], FEW_NOTE],
  alike: ['all values the same', alike],
  narrow: ['a narrow usual, with this flight on it and just outside', narrowRows],
  pressed: ['one of them is pressed: a bar at its side', usualRows(20)],
  focus: ['one of them reached by the keyboard', usualRows(20)],
  beyond: ['a flight before far beyond the others, this one, and both', farRows],
};
export const views = Object.keys(VIEWS), stillAlike = true;
export const keys = { focus: ['Tab', 'Tab'] };
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { usual: BOTH, few: BOTH, alone: BOTH.slice(0, 1), alike: BOTH.slice(0, 1), narrow: BOTH, pressed: BOTH, focus: BOTH.slice(0, 1), beyond: BOTH };

export default function Scene({ view = 'usual' }: { view?: string }) {
  const [name, rows, note] = VIEWS[view];
  return <div style={{ maxWidth: 540, padding: '8px 18px' }}><State name={name}><div style={{ width: '100%' }}><UsualStrip {...STRIP} rows={rows} note={note} pick={view === 'pressed' || view === 'focus' ? { value: view === 'pressed' ? 'speed' : null, press: 'example', label: 'The values', onPick: () => {} } : undefined} under={<p>Example of what opens.</p>} /></div></State></div>;
}

/** No word in a row runs into the next, every mark is in its strip, and the names of the values outside are bold. */
export function check(view = 'usual'): string[] {
  const wrong: string[] = [];
  for (const row of document.querySelectorAll('.wl-usual-strip')) {
    const [name, strip, figure] = [...row.children].map((c) => { const own = document.createRange(); own.selectNodeContents(c); return own.getBoundingClientRect(); }), room = row.children[1].getBoundingClientRect();
    if (name.right > room.left || (figure.left < room.right && figure.width > 0)) wrong.push(`the words of "${row.textContent}" touch its strip`);
    if (figure.height > 24) wrong.push(`the figure of "${row.textContent}" breaks`);
    if (strip.width > 0) for (const mark of row.querySelectorAll('line, path')) { const at = mark.getBoundingClientRect(); if (at.left < room.left - 2 || at.right > room.right + 2) wrong.push('a mark stands outside of its strip'); }
    const bold = Number(getComputedStyle(row.children[0]).fontWeight) >= 700;
    if (bold !== row.hasAttribute('data-outside')) wrong.push(`the name in "${row.textContent}" has the wrong weight`);
  }
  const outside = document.querySelectorAll('[data-outside]').length;
  const wanted = { usual: 3, pressed: 3, focus: 3, narrow: 4, beyond: 2 }[view] ?? 0;
  if (outside !== wanted) wrong.push(`${outside} values are outside, not ${wanted}`);
  // A slim usual is seen above and under the mark, on its own side of it.
  if (view === 'narrow') for (const row of document.querySelectorAll('.wl-usual-strip')) {
    const mark = row.querySelector('.wl-usual-strip__flight')!.getBoundingClientRect();
    for (const end of row.querySelectorAll('.wl-usual-strip__end')) { const at = end.getBoundingClientRect(); if (at.top > mark.top - 5 || at.bottom < mark.bottom + 5) wrong.push(`the mark covers the usual of "${row.textContent}"`); }
  }
  if (view === 'focus' && !document.activeElement?.matches('.wl-usual-strip')) wrong.push('Tab does not go from row to row');
  return wrong;
}
