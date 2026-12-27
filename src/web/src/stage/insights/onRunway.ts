// Where landings came down on their runway: the words and the points of the drawing. The feet are the core's; a place it worked out from the
// recording is "about", and one it can't tell is not drawn. Without its centreline it is a line across the runway.
import { dayText, plural } from '../../insights.ts';
import type { Insights, LogRow } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { touchOf } from './touch.ts';

const NONE = 'not known', RATED = 'or in your band';
export const runwayWords = {
  title: 'On the runway', words: {
    threshold: 'threshold', short: '0', unit: 'ft', larger: ['Landing from the left. Sideways is drawn', 'times larger.'] as [string, string], beyond: 'Beyond the drawing:',
    together: { of: 'One of', place: 'landings on this place.', spot: 'landings drawn on this spot.', next: 'Press it for the next one.', enter: 'Enter opens this one.' },
  },
  head: ['Flight', 'Place', 'Touchdown'] as [string, string, string], empty: 'No landing has a place on its runway.', open: 'Open this flight',
};

/** Feet past the threshold, as the core shows it. */
export const pastOf = (row: LogRow, view: Insights) => row.measures[view.measures.indexOf('point')] ?? null;
/** "about 2,100 ft past the threshold, 10 ft right". Without a side it says nothing of the centreline. */
function placeSay(past: number | null, side: number | null, exact: boolean | null): string {
  if (past === null) return NONE;
  const along = `${exact ? '' : 'about '}${formatNumber(Math.abs(past))} ft ${past < 0 ? 'before' : 'past'} the threshold`;
  return side === null ? along : `${along}, ${side ? `${formatNumber(Math.abs(side))} ft ${side > 0 ? 'right' : 'left'}` : 'on the centreline'}`;
}
/** Where a flight landed, also when that is not where its plan went. */
export const landedAt = (row: LogRow) => row.to ?? row.landedAt;

/** The drawing of these landings, given from the newest to the oldest. Null: none of them has a place on its runway. `beside`: the runways whose scenery lies beside wayPoint's data; there nothing is said of the centreline. */
export function onRunway(rows: readonly LogRow[], view: Insights, beside: (row: LogRow) => boolean = () => false) {
  const landings = rows.map((row) => {
    const past = pastOf(row, view), side = beside(row) ? null : row.side, touch = touchOf(row, view.band), end = landedAt(row);
    return {
      id: row.id, name: [dayText(row.date, view.today), row.from && end ? `${row.from} to ${end}` : end, row.runway && `runway ${row.runway}`].filter(Boolean).join(', '), past, side,
      touch: touch && (touch.held ? 'soft' as const : 'firm' as const), place: placeSay(past, side, row.exact), figure: touch ? [`${touch.figure} ${touch.unit}`, touch.rate].filter(Boolean).join(', ') : 'not recorded',
    };
  }).reverse();
  const placed = landings.filter((l) => l.past !== null).length, rated = rows.some((r) => r.g === null && r.rate !== null);
  return placed === 0 ? null : {
    placed, chart: {
      label: `The runway from above with the touchdowns of ${plural(placed, 'landing')}`, words: runwayWords.words, head: runwayWords.head, empty: runwayWords.empty, landings,
      signs: { newest: 'newest', soft: rated ? `soft, good ${RATED}` : 'soft or good', firm: rated ? 'firm, hard or outside your band' : 'firm or hard', none: 'touchdown not recorded', along: 'centreline not known' },
    },
  };
}
