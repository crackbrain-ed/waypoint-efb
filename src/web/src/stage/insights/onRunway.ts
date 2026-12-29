// Where landings came down on their runway: the words and the points of the drawing. The feet are the core's; a place it worked out from the
// recording is "about", and one it can't tell is not drawn. Without its centreline it is a line across the runway.
import { dayText, plural } from '../../insights.ts';
import type { AirportStats, Insights, LandingWord, LogRow, PageFlight } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { touchOf } from './touch.ts';

/** Beside every place the sim did not give. */
export const ABOUT_PLACE = 'A place marked "about" is worked out from the recording.';
const NONE = 'not known', RATED = 'or in your band';
export const runwayWords = {
  title: 'On the runway', words: {
    threshold: 'threshold', short: '0', unit: 'ft', larger: ['Landing from the left. Sideways is drawn', 'times larger.'] as [string, string], beyond: 'Beyond the drawing:', more: ['and', 'more'] as [string, string],
    together: { of: 'One of', place: 'landings on this place.', spot: 'landings drawn on this spot.', next: 'Press it for the next one.', enter: 'Enter opens this one.' },
  },
  head: ['Flight', 'Place', 'Touchdown'] as [string, string, string], empty: 'No landing has a place on its runway.', open: 'Open this flight',
};
export const roseWords = {
  title: 'The wind when you landed here', lead: 'You land upwards here. Each point is a landing, on the side its wind came from. Farther out is stronger.', unit: 'kt',
  beyond: 'Beyond the drawing:', more: ['and', 'more'] as [string, string], together: { ...runwayWords.words.together, place: 'landings with this wind.' }, head: ['Flight', 'Wind', 'Place and touchdown'] as [string, string, string],
  signs: { newest: 'newest', in: 'within 20 ft of the centreline', out: 'farther off', none: 'centreline not known' },
};

/** The two parts of a wind on a runway in whole knots, as the core has them: plus from the left, plus from ahead. */
export interface OnRunway { across: number | null; ahead: number | null }
/** "8 kt ahead, 9 kt from the right". Null without either. */
export function windText({ across, ahead }: OnRunway): string | null {
  if (across === null && ahead === null) return null;
  return [ahead && `${Math.abs(ahead)} kt ${ahead > 0 ? 'ahead' : 'behind'}`, across && `${Math.abs(across)} kt from the ${across > 0 ? 'left' : 'right'}`].filter(Boolean).join(', ') || 'none along or across';
}
/** The same for a drawing, against the way flown. Null: a part of it is missing, so no direction can be drawn. */
export const windAlong = ({ across, ahead }: OnRunway) => (across === null || ahead === null ? null : { along: 0 - ahead, across });
/** The air over the runway at one landing. */
export const airOf = (on: OnRunway, why = '') => { const text = windText(on); return { wind: windAlong(on), text: text ? `the wind at touchdown: ${text}` : `the wind at touchdown is not known.${why && ` ${why}`}` }; };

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

/** A landing to be drawn: `end` is where it was, `side` is null where nothing may be said of the centreline. */
export interface LandedOn extends OnRunway { id: string; date: string; from: string | null; end: string | null; runway: string | null; past: number | null; side: number | null; exact: boolean | null; g: number | null; word: LandingWord | null; rate: number | null }
/** One of the logbook. `beside`: the scenery of its runway lies beside wayPoint's data; there nothing is said of the centreline. */
export const landedOn = (row: LogRow, view: Insights, beside = false): LandedOn => ({ ...row, end: landedAt(row), past: pastOf(row, view), side: beside ? null : row.side, across: row.windLeft, ahead: row.windAhead });
/** "22 Dec, XEXB to XEXA". */
export const flightName = ({ date, from, end }: Pick<LandedOn, 'date' | 'from' | 'end'>, today: string) => [dayText(date, today), from && end ? `${from} to ${end}` : end].filter(Boolean).join(', ');

const besideAt = ({ airports }: Insights, end: string | null, runway: string | null): NonNullable<AirportStats['runways']>['runways'][number] | undefined =>
  airports.airports.find((a) => a.code === end)?.runways?.runways.find((r) => r.runway === runway && r.sceneryBeside);
const MOST = 3;
/** The runways whose scenery lies beside wayPoint's data, each by its name: "24", or "24 at XEXB". `landings`: how many of those shown it is about. Null without one. */
export const besideSay = (names: readonly string[], landings?: number): string | null => {
  const some = names.slice(0, MOST), left = names.length - some.length, all = left ? [...some, `${left} more`] : some;
  return all.length ? `The scenery of runway ${all.length > 1 ? `${all.slice(0, -1).join(', ')} and ` : ''}${all.at(-1)} doesn't fit wayPoint's data. The centreline is not judged there${landings === undefined ? '' : `, at ${plural(landings, 'landing')}`}.` : null;
};
/** The same for these flights, wherever they landed. The airport's own page tells it by the core's count of its runways, and so does this. */
export function besideOf(flights: readonly PageFlight[], view: Insights): string | null {
  const rows = new Map(view.logbook.map((r) => [r.id, r])), names = flights.flatMap(({ id }) => { const row = rows.get(id), end = row ? landedAt(row) : null; return row && besideAt(view, end, row.runway) ? [`${row.runway} at ${end}`] : []; });
  return besideSay([...new Set(names)], names.length);
}

/** So many landings are drawn with their wind, and so close to the centreline one is within it, in feet. */
export const WINDS = 60;
const WITHIN = 20;
const offSay = ({ side, exact }: LandedOn) => (side === null ? 'Centreline not known' : side ? `${exact ? '' : 'About '}${formatNumber(Math.abs(side))} ft off the centreline` : 'On the centreline');
/** The wind at each of these landings, given from the newest to the oldest, each seen along its own runway. One whose runway or wind is not known is not among them. Null under two. */
export function roseOf(rows: readonly LandedOn[], view: Pick<Insights, 'today' | 'band'>, label: string) {
  const landings = rows.slice(0, WINDS).flatMap((row) => {
    const wind = windAlong(row), touch = touchOf(row, view.band);
    if (!wind || row.runway === null) return [];
    return [{ id: row.id, name: `${flightName(row, view.today)}, runway ${row.runway}`, wind, text: windText(row)!, near: row.side === null ? null : Math.abs(row.side) <= WITHIN, more: `${offSay(row)}, ${touch ? `${touch.figure} ${touch.unit}` : 'touchdown not recorded'}.` }];
  }).reverse(), { lead, unit, beyond, more, together, head, signs } = roseWords;
  return landings.length < 2 ? null : { label, landings, words: { lead, unit, beyond, more, together }, head, signs };
}

/** The drawing of these landings, given from the newest to the oldest. Null: none of them has a place on its runway. */
export function onRunway(rows: readonly LandedOn[], view: Pick<Insights, 'today' | 'band'>) {
  const landings = rows.map((row) => {
    const { past, side, runway } = row, touch = touchOf(row, view.band);
    return {
      id: row.id, name: [flightName(row, view.today), runway && `runway ${runway}`].filter(Boolean).join(', '), past, side,
      touch: touch && (touch.held ? 'soft' as const : 'firm' as const), place: placeSay(past, side, row.exact), figure: touch ? [`${touch.figure} ${touch.unit}`, touch.rate].filter(Boolean).join(', ') : 'not recorded', air: airOf(row),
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
