// The rows of what is asked around a countdown. When one ends, its row keeps its height for a moment and the place of its press stays empty: a
// press that comes too late then finds nothing under it, neither the next flight nor the press of the next countdown, which comes there when the moment is over.

/** How long the place of a press stays empty, in ms. */
export const HELD = 2000;

/** A row of the page. `q`: what stands there now. `gone`: the countdown that stood there and has ended, while its place is held. */
export interface Slot<Q extends Counts = Counts> { key: string; q: Q | null; gone: { q: Q; at: number } | null }
export interface Counts { key: string; presses: readonly { press: string; args: object }[] }

const STOPS = ['deb.leave', 'dis.stop'];
/** The countdown of a row, by its press and its round. */
const countOf = (q: Counts | null): string | null => { const stop = q?.presses.find((p) => STOPS.includes(p.press)); return stop ? `${stop.press} ${JSON.stringify(stop.args)}` : null; };

export const counting = (q: Counts): boolean => countOf(q) !== null;

/** The rows as they stand now, from those that stood before. Null: nothing counts and nothing is held, so the page stands as always. Asked again with the same, it answers the same. */
export function slotsOf<Q extends Counts>(was: readonly Slot<Q>[] | null, now: readonly Q[], at: number): Slot<Q>[] | null {
  const slots = (was ?? []).map((slot): Slot<Q> => {
    const q = now.find((n) => n.key === slot.key) ?? null, before = countOf(slot.q), ended = before !== null && countOf(q) !== before;
    return { key: slot.key, q, gone: ended ? { q: slot.q!, at } : slot.gone };
  });
  // What is new stands where a row has ended, so that nothing under it moves; what finds no place comes after the others.
  for (const q of now) {
    if (slots.some((slot) => slot.q === q)) continue;
    const free = slots.find((slot) => !slot.q);
    if (free) Object.assign(free, { key: q.key, q });
    else slots.push({ key: q.key, q, gone: null });
  }
  // A row that has ended keeps its height while a countdown under it still runs or its place is held: else that press would move away, and another come under the finger.
  // Presses that come back then stand under it: what counts there never moves from the finger.
  const kept: Slot<Q>[] = [], back: Slot<Q>[] = [];
  for (const slot of slots.reverse()) {
    const over = slot.gone && at - slot.gone.at >= HELD, under = kept.some((k) => k.gone || countOf(k.q));
    if (over && (countOf(slot.q) || !under)) slot.gone = null;
    else if (over && slot.q?.presses.length) {
      back.unshift({ key: slot.key, q: slot.q, gone: null });
      Object.assign(slot, { key: `${slot.key} ended`, q: null });
    }
    if (slot.q || slot.gone) kept.unshift(slot);
  }
  kept.push(...back);
  return kept.some((slot) => slot.gone || countOf(slot.q)) ? kept : null;
}

/** When the next place that is held is free again. */
export const freeAt = (slots: readonly Slot[] | null, at: number): number | null => { const all = (slots ?? []).flatMap((slot) => (slot.gone && slot.gone.at + HELD > at ? [slot.gone.at + HELD] : [])); return all.length ? Math.min(...all) : null; };
