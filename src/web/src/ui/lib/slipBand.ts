// The parts of an evening under its drawing: a cell from the first moment of each to its last, and its words in the cell or under it. No DOM.
import { wordWidth } from './chart.ts';

/** In pixels: how high a cell is where it holds words and where it holds none, the row of words under the cells with the air over it, and the whole band. */
export const CELL = 44, BARE = 12, ROW = 56, BAND = CELL + ROW;
/** From this width of the drawing on the words stand at the cells, under it in a list. */
export const LIST = 700;
/** A cell holds words from this width on, and so much air at each side of them. */
const HOLDS = 130, AIR = 10;
/** Between two words under the cells; the room of the last one; the least width of a press. */
const APART = 16, LAST = 108, LEAST = 48;
/** How far a line comes down from its cell: to its words, or to where it turns to them, and how far it goes over them then. */
const DOWN = 12, TURN = 10, OVER = 20;

/** `open`: its end was not recorded, so it goes as far as the aircraft can stand in it. */
export interface Cell { part: number; left: number; right: number; open: boolean }
type Minutes = readonly (number | null)[];

/** `minutes`: the five moments. A part without a beginning has no cell, and one without an end only where nothing was seen after it. `end`: the last minute that was recorded. */
export function cellsOf(minutes: Minutes, end: number | null, x: (minute: number) => number): Cell[] {
  return minutes.slice(0, 4).flatMap((from, part) => {
    const own = minutes[part + 1], to = own ?? (minutes.slice(part + 1).some((m) => m !== null) ? null : end);
    return from === null || to === null || to < from || (own === null && to === from) ? [] : [{ part, left: x(from), right: x(to), open: own === null }];
  });
}

/** Where the words of a part stand, 4 being the stand. `inside`: in its cell. `last`: they end at their right edge. `tie`: the line from the cell down to them. */
export interface Words { part: number; left: number; width: number; inside: boolean; last: boolean; tie?: string }
/** `texts`: the two lines of each part, none for a part that has no words. A part that the flight never came to has none here either. */
export function wordsOf(cells: readonly Cell[], minutes: Minutes, texts: readonly (readonly [string, string] | null)[], x: (minute: number) => number, left: number, right: number): Words[] {
  const long = (part: number) => Math.max(LEAST, wordWidth(texts[part]![0]), wordWidth(texts[part]![1], true)), cellOf = (part: number) => cells.find((c) => c.part === part);
  const told = texts.flatMap((text, part) => (text && (cellOf(part) || minutes.slice(part + 1).some((m) => m !== null) || (part === 4 && minutes[4] !== null)) ? [part] : []));
  const holds = (part: number) => { const cell = cellOf(part); return !!cell && cell.right - cell.left >= Math.max(HOLDS, long(part) + 2 * AIR); };
  const inside = told.filter(holds).map((part): Words => { const cell = cellOf(part)!; return { part, left: cell.left, width: cell.right - cell.left, inside: true, last: false }; });
  const under = told.filter((part) => !holds(part)), stand = minutes[4], sum = under.reduce((all, part) => all + long(part), 0);
  // Where the drawing is too small for all of them they stand closer.
  const apart = Math.min(APART, (right - sum) / Math.max(1, under.length - 1));
  // The stand and the taxi in end at their place, the others begin there. One whose beginning was not seen stands before the moment that ended it.
  const at = under.map((part) => {
    const cell = cellOf(part), from = minutes[part], next = minutes.slice(part + 1).find((m) => m !== null) ?? 0;
    if (part > 2) return (part === 4 ? x(stand!) : cell ? (cell.left + cell.right) / 2 - AIR : right) - long(part);
    return from !== null ? x(from) + AIR : Math.max(left, x(next) - AIR - long(part));
  });
  const after = (i: number) => (i ? at[i - 1] + long(under[i - 1]) + apart : 0);
  under.forEach((part, i) => { if (part < 3) at[i] = Math.max(at[i], after(i)); });
  for (let i = under.length - 1, free = right; i >= 0; i--) { at[i] = Math.min(at[i], free - long(under[i])); free = (under[i] === 4 ? Math.min(at[i], x(stand!) - LAST) : at[i]) - apart; }
  under.forEach((_, i) => { at[i] = Math.max(at[i], after(i)); });
  const words = under.map((part, i): Words => ({ part, left: at[i], width: long(part), inside: false, last: part > 2 }));
  return [...inside, ...tied(words, (part) => { const cell = cellOf(part); return part === 4 ? x(stand!) : cell && (cell.left + cell.right) / 2; })].sort((a, b) => a.part - b.part);
}
/** Each with its line. Those that turn to the same side have a height of their own, in an order in which none crosses another. */
function tied(words: readonly Words[], from: (part: number) => number | undefined): Words[] {
  const sides = words.map((w) => { const at = from(w.part); return at === undefined ? 0 : Math.sign(Math.max(0, w.left - at) - Math.max(0, at - w.left - w.width)); });
  return words.map((w, i) => {
    const at = from(w.part), side = sides[i], same = sides.filter((s) => s === side).length, lower = sides.filter((s, j) => s === side && (side > 0 ? j < i : j > i)).length;
    if (at === undefined) return w;
    return { ...w, tie: side ? `M${at} ${CELL}v${TURN - lower * Math.min(3, (TURN - 2) / Math.max(1, same - 1))}H${side > 0 ? w.left + OVER : w.left + w.width - OVER}` : `M${at} ${CELL}v${DOWN}` };
  });
}
