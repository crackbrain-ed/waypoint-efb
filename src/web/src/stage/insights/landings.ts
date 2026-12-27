// What the four pages of a landing share: how it touches down, where on the runway, with the wind across and at night. Each page is figures,
// sentences, a drawing to pick a landing from, and for two groups of landings their rows. What none of them can tell says so.
import { dayText, plural } from '../../insights.ts';
import type { Answer, Insights, LogRow, MeasureId, PageFlight, Pair } from '../../state.ts';
import { answerIn } from './answers.ts';
import { flightName, landedAt, runwayWords, type onRunway } from './onRunway.ts';

export interface LandingFigure { id: string; label: string; figure?: string; unit?: string; sign?: string; under?: string }
/** Every landing as a point over time. The name has a # for the count of what is shown. */
interface Trend {
  form: 'dots'; label: string; head: [string, string]; scale: { from: number; to: number }; side: { at: number; text: string }[]; lines: true; also: { name: string; none: string }; usual?: string; none: string;
  signs: { in: string; out: string; newest: string; none?: string; usual?: string };
  points: { id: string; name: string; value: number | null; inBand: boolean; figure: string; also: string | null; said: string; strong?: string; usual?: { value: number; figure: string } | null; month?: string }[];
}
interface Along { unit: string; step: number; to: number; most: number }
/** Two values of each landing against each other. */
interface Field {
  label: string; along: Along; up: Along; words: Pick<typeof runwayWords.words, 'beyond' | 'more' | 'together'>; head: [string, string, string]; signs: { newest: string; each: string; none: string }; empty: string;
  points: { id: string; name: string; along: number; up: number | null; place: string; figure: string }[];
}
export type LandingChart = { kind: 'trend'; line: Trend } | { kind: 'runway'; line: NonNullable<ReturnType<typeof onRunway>>['chart'] } | { kind: 'field'; line: Field };
interface Cell { text: string; strong?: boolean; quiet?: boolean; under?: string }
interface Row { id: string; name: string; cells: Cell[] }
export interface LandingDrawn {
  figures: LandingFigure[];
  /** What changed, a sentence for each measure. */
  changed: string[];
  says: string[];
  title: string | null;
  sub: string | null;
  chart: LandingChart | null;
  /** In place of a drawing. */
  empty: string | null;
  /** The only landing: a drawing with one has nothing to pick, so its words and the way to it stand by themselves. */
  only: { id: string; said: string } | null;
  notes: string[];
  groups: { title: string; table: { head: string[]; rows: Row[]; least: number }; note: string } | null;
}
export const landingWords = { changed: 'Changed.', open: runwayWords.open };

/** From so many flights on a type on something can be called changed, and the first ten stand beside the last ten. */
export const CHANGED_FROM = 60;
/** Under so many flights each landing stands alone: no range, no counts. */
export const ALONE = 5;
export const TOGETHER = 'It says what goes together, not why.';
export const NOT_KNOWN = 'not known', NO_CENTRELINE = 'centreline not known';

export const rowOf = (view: Insights, id: string): LogRow | undefined => view.logbook.find((r) => r.id === id);
/** "22 Dec, XEXB to XEXA", also where the flight landed elsewhere. */
export function nameOf(one: PageFlight, view: Insights): string {
  const row = rowOf(view, one.id);
  return flightName({ ...one, end: one.to ?? (row ? landedAt(row) : null) }, view.today);
}
/** Over the figures of the newest one: "Last flight", or its day where a newer flight is not among them. */
export const lastLabel = ({ id, date }: PageFlight, view: Insights) => (id === view.logbook[0]?.id ? 'Last flight' : `On ${dayText(date, view.today)}`);

const OVER: Partial<Record<MeasureId, [over: string, under: string]>> = {
  touchdown: ['higher in G than', 'lower in G than'], point: ['farther past the threshold than', 'nearer to the threshold than'], centreline: ['farther off the centreline than', 'nearer to the centreline than'],
};
/** What the core says changed, with its rule. No word of better or worse. */
export const changedOf = (view: Insights, id: 'landing' | 'runway'): string[] => ((answerIn(view, id) as Answer).changes).flatMap(({ measure, over, count, gaps, sinceOn }) => {
  const words = OVER[measure as MeasureId];
  return words ? [`${count} of your last 20 landings${gaps ? ' that can be told' : ''} were ${words[over ? 0 : 1]} 30 of the 40 before them, since ${dayText(sinceOn, view.today)}.`] : [];
});

const FEW = 'too few to say';
interface Group { name: string; off: Pair['first']; touch: Pair['first'] }
/** Two groups side by side: their landings, and the middle of each. A middle that rests on fewer landings says on how many. */
export function groupRows(groups: readonly Group[], offText: (feet: number) => string): Row[] {
  return groups.map(({ name, off, touch }) => {
    const all = Math.max(off.count, touch.count), cell = ({ count, middle }: Pair['first'], text: (value: number) => string): Cell => {
      const under = count < all ? { under: `of ${plural(count, 'landing')}` } : {};
      return middle === null ? { text: FEW, quiet: true, ...under } : { text: text(middle), strong: true, ...under };
    };
    return { id: off.id, name, cells: [{ text: `${all}`, strong: true }, cell(off, offText), cell(touch, (g) => `${g.toFixed(2)} G`)] };
  });
}
export const groupHead = (first: string): string[] => [first, 'Landings', 'Off the centreline', 'Touchdown'];
