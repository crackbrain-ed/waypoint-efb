/** The countdown in the tracker has a row of its own beside what is asked. */
export const ownRow = (key: string, counts: boolean): boolean => counts && key === 'tracker';
/** In which order they stand while something counts down: as they stood before, and its own row last, so that nothing moves for it. */
export function inPlace<Q extends { key: string }>(rows: readonly Q[], counts: (q: Q) => boolean, was: readonly string[] = []): readonly Q[] {
  const at = (q: Q) => { const i = was.indexOf(q.key); return i >= 0 ? i : was.length + (ownRow(q.key, counts(q)) ? 1 : 0); };
  return rows.some(counts) ? [...rows].sort((a, b) => at(a) - at(b)) : rows;
}
