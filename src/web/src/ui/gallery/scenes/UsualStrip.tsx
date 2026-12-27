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
  beyond: ['a flight before far beyond the others, this one, and both', farRows],
};
export const views = Object.keys(VIEWS), stillAlike = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { usual: BOTH, few: BOTH, alone: BOTH.slice(0, 1), alike: BOTH.slice(0, 1), narrow: BOTH, beyond: BOTH };

export default function Scene({ view = 'usual' }: { view?: string }) {
  const [name, rows, note] = VIEWS[view];
  return <div style={{ maxWidth: 540, padding: '8px 18px' }}><State name={name}><div style={{ width: '100%' }}><UsualStrip {...STRIP} rows={rows} note={note} /></div></State></div>;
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
  const wanted = { usual: 3, narrow: 4, beyond: 2 }[view] ?? 0;
  if (outside !== wanted) wrong.push(`${outside} values are outside, not ${wanted}`);
  // The mark is seen above and under a slim usual, and the usual beside the mark.
  if (view === 'narrow') for (const row of document.querySelectorAll('.wl-usual-strip')) {
    const [middle, mark] = ['middle', 'flight'].map((kind) => {
      // The box of a line is without its thickness.
      const line = row.querySelector(`.wl-usual-strip__${kind}`)!, { left, top, bottom } = line.getBoundingClientRect(), half = parseFloat(getComputedStyle(line).strokeWidth) / 2;
      return { left: left - half, right: left + half, width: 2 * half, top, bottom };
    });
    if (middle.width < mark.width + 3 || (mark.left < middle.left + 1 && mark.right > middle.right - 1)) wrong.push(`the mark covers the usual of "${row.textContent}"`);
    if (mark.top > middle.top - 4 || mark.bottom < middle.bottom + 4) wrong.push(`the usual covers the mark of "${row.textContent}"`);
  }
  return wrong;
}
