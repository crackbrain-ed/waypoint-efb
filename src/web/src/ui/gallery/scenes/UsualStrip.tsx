import { UsualStrip, type UsualRow } from '../../data/UsualStrip.tsx';
import { FEW_NOTE, STRIP, usualRows } from '../measures.ts';
import { State } from '../State.tsx';

const alike = usualRows(12).map((r): UsualRow => ({ ...r, before: r.before.map(() => r.value!), usual: { from: r.value!, to: r.value! }, outside: false }));
const VIEWS: Record<string, [name: string, rows: UsualRow[], note?: string]> = {
  usual: ['three values outside their usual', usualRows(20)],
  few: ['three flights before this one: only ticks', usualRows(3), FEW_NOTE],
  alone: ['one flight before this one, none, and one that can\'t be told', [{ ...usualRows(1)[0] }, { ...usualRows(1)[1], before: [] }, { ...usualRows(1)[2], figure: "can't tell", value: null }], FEW_NOTE],
  alike: ['all values the same', alike],
};
export const views = Object.keys(VIEWS), stillAlike = true;
const BOTH: [number, number][] = [[1280, 800], [390, 844]];
export const kept = { usual: BOTH, few: BOTH, alone: BOTH.slice(0, 1), alike: BOTH.slice(0, 1) };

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
    if (strip.width > 0) for (const mark of row.querySelectorAll('line')) { const at = mark.getBoundingClientRect(); if (at.left < room.left - 2 || at.right > room.right + 2) wrong.push('a mark stands outside of its strip'); }
    const bold = Number(getComputedStyle(row.children[0]).fontWeight) >= 700;
    if (bold !== row.hasAttribute('data-outside')) wrong.push(`the name in "${row.textContent}" has the wrong weight`);
  }
  const outside = document.querySelectorAll('[data-outside]').length;
  if (outside !== (view === 'usual' ? 3 : 0)) wrong.push(`${outside} values are outside`);
  return wrong;
}
