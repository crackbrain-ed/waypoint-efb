// Where ATC was online along the last flights, and the positions of the newest one that kept them. Online is where the aircraft was: whether the
// pilot spoke to anyone is not known, so no word here says it. Which position counts is the core's (Insights/AnswerPages.cs).
import { blockText, dayText, plural, routeText } from '../../insights.ts';
import type { AtcOn, AtcPage, Insights, PageFlight, PositionOn } from '../../state.ts';
import { formatTime } from '../../wire/format.ts';

const KIND: Record<PositionOn['kind'], string> = { centre: 'Centre', approach: 'Approach', tower: 'Tower' };
const STATES = ['online', 'noneSeen', 'unknown'] as const;
export const lanes = {
  signs: { online: 'ATC online where you were', noneSeen: 'none online', unknown: 'not known' }, ends: ['take-off', 'landing'] as [string, string],
  head: ['Flight', 'ATC online', 'None online', 'Not known'] as [string, string, string, string], empty: 'No flight with an ATC record yet.',
};
export const positions = { label: 'ATC online on this flight', head: ['Position', 'From', 'To'], least: 420 };

const nameOf = ({ date, from, to }: PageFlight, today: string) => [dayText(date, today), routeText(from, to)].filter(Boolean).join(', ');
const minutes = (from: string, to: string) => (Date.parse(to) - Date.parse(from)) / 60_000;
function laneOf(flight: AtcOn, today: string) {
  const { id, along } = flight, off = along[0]?.from, all = off ? minutes(off, along.at(-1)!.to) || 1 : 1;
  const long = (state: (typeof STATES)[number]) => { const some = along.filter((a) => a.state === state).reduce((n, a) => n + minutes(a.from, a.to), 0); return some > 0 && some < 0.5 ? 'under 1 min' : blockText(some); };
  return {
    id, name: nameOf(flight, today), short: dayText(flight.date, today), spans: along.map((a) => ({ state: a.state, from: minutes(off!, a.from) / all, to: minutes(off!, a.to) / all })),
    cells: STATES.map(long) as [string, string, string],
  };
}

/** Why there is no position: that none was seen is something else than that nobody knows. */
function nobody({ along }: AtcOn): string {
  const none = along.some((a) => a.state === 'noneSeen'), unknown = along.some((a) => a.state === 'unknown');
  return !none ? 'Not known for this flight.' : unknown ? 'None online in the part of the flight that is known.' : 'None online on this flight.';
}

export function atcDrawn({ flights, positions: all }: AtcPage, { logbook, today }: Pick<Insights, 'logbook' | 'today'>) {
  const newest = flights.at(-1);
  return {
    title: flights.length === 1 ? 'One flight' : `Last ${plural(flights.length, 'flight')}`,
    label: `Where ATC was online on ${flights.length === 1 ? 'one flight' : `${flights.length} flights, the newest first`}`,
    lanes: [...flights].reverse().map((f) => laneOf(f, today)),
    last: newest && {
      title: newest.id === logbook[0]?.id ? 'Last flight' : nameOf(newest, today),
      // As the network names the place. It is never the name of a person.
      rows: all.map(({ kind, callsign, name, from, to }, i) => ({
        id: `p${i}`, name: name ?? callsign ?? KIND[kind], ...(name !== null && callsign !== null && { beside: callsign }), cells: [{ text: formatTime(from) }, { text: formatTime(to) }],
      })),
      none: all.length ? null : nobody(newest),
    },
  };
}
