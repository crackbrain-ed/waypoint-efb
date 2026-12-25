// What of the line ahead looks otherwise than at the last reading: only that fades in, not the parts of it that stay as they were.
import type { LineStretch, StretchKind } from './geometry.ts';

/** The looks of what ATC there is ahead. */
const ATC: readonly StretchKind[] = ['aheadAtc', 'aheadNoAtc', 'aheadUnknown'];
export interface Range { from: number; to: number; kind: StretchKind }
/** One that has come. Its id stays, so that it fades once. */
export interface Come extends Range { id: number }
export const aheadOf = (stretches: readonly LineStretch[]): Range[] => stretches.filter((s) => ATC.includes(s.kind));

/** The miles of a span are measured from the aircraft, so its ends move a little from one reading to the next. */
const SLACK = 0.3;
/** What is left of `range` where none of its kind was, each end where the old one stood. */
function outside(range: Range, was: Range[]): Range[] {
  let left = [range];
  for (const old of was.filter((w) => w.kind === range.kind)) {
    left = left.flatMap((r) => (old.to + SLACK <= r.from || old.from - SLACK >= r.to ? [r] : [
      ...(old.from - r.from > SLACK ? [{ ...r, to: old.from }] : []), ...(r.to - old.to > SLACK ? [{ ...r, from: old.to }] : []),
    ]));
  }
  return left;
}

/** Those that have come with this reading, and those of before that still stand. */
export function changed(was: Range[], now: Range[], before: Come[]): Come[] {
  const stands = before.filter((b) => now.some((n) => n.kind === b.kind && n.from < b.to && n.to > b.from));
  let id = Math.max(0, ...before.map((b) => b.id));
  return [...stands, ...now.flatMap((n) => outside(n, was)).map((r) => ({ ...r, id: ++id }))];
}

/** One that has come may be cut in two by a later station: the first part keeps its key, so it does not fade again. */
export function keysOf() {
  const times = new Map<number, number>();
  return (id: number) => {
    const n = (times.get(id) ?? 0) + 1;
    times.set(id, n);
    return n === 1 ? `new-${id}` : `new-${id}-${n}`;
  };
}

/** A stretch in its pieces: those that have come, and what stood there already. */
export function pieces({ from, to, kind }: Range, come: Come[]): { from: number; to: number; id?: number }[] {
  const out: { from: number; to: number; id?: number }[] = [];
  let at = from;
  for (const c of come.filter((x) => x.kind === kind && x.from < to && x.to > from).sort((a, b) => a.from - b.from)) {
    const start = Math.max(at, c.from), end = Math.min(to, c.to);
    if (end <= start) continue;
    if (start > at) out.push({ from: at, to: start });
    out.push({ from: start, to: end, id: c.id });
    at = end;
  }
  return at < to ? [...out, { from: at, to }] : out;
}
