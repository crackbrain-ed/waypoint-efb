// Where the labels of a chart stand, in two rows, so that no two touch. No DOM.

export interface Label<K extends string = string> {
  key: K;
  /** Where its point is, in percent of the chart. */
  x: number;
  anchor: 'start' | 'end';
  text: string;
  /** A second line under the text. */
  words: string;
}
export interface LabelPlace { row: 1 | 2; anchor: 'start' | 'end' }

/**
 * A place for each label in a chart of `width` pixels: the first row or the second, so that no two labels touch. The
 * first of the list chooses first. A second row's label must not be crossed by the leader of a mark whose label is on
 * the first. `free` is false where no place was left: it stands on another one then, or outside.
 */
export function placeLabels<K extends string>(marks: Label<K>[], width: number, character: number): Partial<Record<K, LabelPlace & { free: boolean }>> {
  const places: Partial<Record<K, LabelPlace & { free: boolean }>> = {};
  const taken: { row: number; from: number; to: number }[] = [];
  for (const mark of marks) {
    const other = mark.anchor === 'end' ? 'start' : 'end';
    const tries: LabelPlace[] = [{ row: 1, anchor: mark.anchor }, { row: 1, anchor: other }, { row: 2, anchor: mark.anchor }, { row: 2, anchor: other }];
    const span = ({ anchor }: LabelPlace) => {
      const w = Math.max(mark.text.length, mark.words.length) * character;
      const at = ((mark.x + (anchor === 'end' ? -0.5 : 0.5)) / 100) * width;
      return anchor === 'end' ? { from: at - w, to: at } : { from: at, to: at + w };
    };
    const free = (place: LabelPlace) => {
      const { from, to } = span(place);
      if (from < 0 || to > width || taken.some((t) => t.row === place.row && from <= t.to && t.from <= to)) return false;
      return place.row === 1 || marks.every((m) => {
        const x = (m.x / 100) * width;
        return m.key === mark.key || places[m.key]?.row === 2 || x < from || x > to;
      });
    };
    const found = tries.find(free), place = found ?? tries[tries.length - 1];
    places[mark.key] = { ...place, free: !!found };
    taken.push({ row: place.row, ...span(place) });
  }
  return places;
}
