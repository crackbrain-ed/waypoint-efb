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

/** `minutes`: the five moments. A part without a beginning has no cell. `end`: the last minute that was recorded. */
export function cellsOf(minutes: Minutes, end: number | null, x: (minute: number) => number): Cell[] {
  return minutes.slice(0, 4).flatMap((from, part) => {
    const own = minutes[part + 1], to = own ?? minutes.slice(part + 1).find((m) => m !== null) ?? end;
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
  const under: Words[] = [], place = (part: number, at: number, last = false) => under.push({ part, left: at, width: long(part), inside: false, last });
  // From the right the stand and the taxi in, from the left the others; what is left of the one before it moves on.
  let free = right;
  if (told.includes(4)) { const at = x(minutes[4]!) - long(4); place(4, at, true); free = Math.min(at, x(minutes[4]!) - LAST) - APART; }
  if (told.includes(3) && !holds(3)) { const cell = cellOf(3), end = Math.min(free, cell ? (cell.left + cell.right) / 2 - AIR : free); place(3, end - long(3), true); free = end - long(3) - APART; }
  // A part without a cell stands before the moment that ended it.
  const wanted = (part: number) => { const cell = cellOf(part), next = minutes.slice(part + 1).find((m) => m !== null) ?? 0; return cell ? cell.left + AIR : Math.max(left, x(next) - AIR - long(part)); };
  const first = told.filter((part) => part < 3 && !holds(part)), at: number[] = [];
  for (const part of first) at.push(Math.max(wanted(part), at.length ? at.at(-1)! + long(first[at.length - 1]) + APART : 0));
  for (let i = first.length - 1; i >= 0; i--) { at[i] = Math.min(at[i], free - long(first[i])); free = at[i] - APART; }
  first.forEach((part, i) => place(part, at[i]));
  return [...inside, ...under.map((one) => ({ ...one, tie: tieOf(one, cellOf(one.part), minutes[4] === null ? null : x(minutes[4])) }))].sort((a, b) => a.part - b.part);
}
function tieOf({ part, left, width }: Words, cell: Cell | undefined, stand: number | null): string | undefined {
  if (part === 4) return `M${stand} ${CELL}v${DOWN}`;
  if (!cell) return undefined;
  const from = (cell.left + cell.right) / 2, right = left + width;
  return from >= left && from <= right ? `M${from} ${CELL}v${DOWN}` : `M${from} ${CELL}v${TURN}H${from > right ? right - OVER : left + OVER}`;
}
