// One flight of the same type beside the one that is open: the ones to choose from, both heights on one scale with the landings one above the
// other, and the values of each. The two are only set side by side: neither is called better, and what one of them lacks says why.
import type { BesideFlight, FlightPage, HeightLine } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { dayOf, LATER, unknown, whyOf } from './flight.ts';
import { lateBy, measures } from './measures.ts';
import { whyNot } from './slip.ts';

export const besideWords = {
  title: 'Beside another flight', choose: 'Choose a flight', label: 'Beside', explain: 'Flights with the same type, newest first.', close: 'Close', reading: 'Reading the other flight', unread: "The other flight can't be read now.", again: 'Try again',
  open: 'Open the other flight', value: 'Value',
};
const GROUPS = { sameRoute: 'Same route', sameLanding: 'Same landing' } as const;
const nameOf = ({ date, from, to }: BesideFlight) => `${dayOf(date)}, ${from ?? unknown} to ${to ?? unknown}`;

/** Empty: nothing to put beside it, and the part is left out. */
export const choicesOf = ({ beside }: FlightPage) => (['sameRoute', 'sameLanding'] as const).flatMap((group) => beside[group].map((f) => ({ id: f.id, text: nameOf(f), group: GROUPS[group] })));

/** So many words along the ground at most, and lines across. */
const MOST = 6;
const stepOf = (to: number, steps: readonly number[]) => steps.find((step) => to / step < MOST) ?? steps.at(-1)!;
const beforeText = (minutes: number) => (minutes % 60 ? `${minutes} min before` : `${minutes / 60} h before`);
const longText = (minutes: number) => `${Math.floor(minutes / 60)}:${`${minutes % 60}`.padStart(2, '0')} h before the landing`;
const highest = ({ points }: HeightLine) => points.reduce<number | null>((most, { feet }) => (feet !== null && (most === null || feet > most) ? feet : most), null);

/** Both flights as they are drawn, with one scale for the two. */
function heightsOf(names: readonly [string, string], lines: readonly [HeightLine, HeightLine]) {
  const all = lines.flatMap((l) => l.points), feet = all.flatMap((p) => p.feet ?? []), from = Math.min(-1, ...all.map((p) => p.minute)), top = Math.max(1000, ...feet);
  const up = stepOf(top, [1000, 2000, 5000, 10000]), along = stepOf(-from, [15, 30, 60, 120, 240]), high = Math.ceil(top / up) * up;
  const [own, other] = lines.map(({ points }, i) => {
    const most = highest({ points, reason: null });
    return { name: names[i], points, cells: [points.length ? longText(Math.round(-points[0].minute)) : unknown, most === null ? unknown : `about ${formatNumber(most)} ft`] };
  });
  return {
    label: `The heights of both flights, by the time to the landing. ${names[0]} is the full line, ${names[1]} the dotted one.`, own, other, scale: { from, low: Math.min(0, ...feet), high },
    heights: Array.from({ length: high / up + 1 }, (_, i) => ({ at: i * up, text: `${formatNumber(i * up)} ft` })),
    times: [{ at: 0, text: 'landing' }, ...Array.from({ length: Math.floor(-from / along) }, (_, i) => ({ at: -(i + 1) * along, text: beforeText((i + 1) * along) }))],
    head: ['Flight', 'Begins', 'Highest'], ...(!feet.length && { empty: 'Neither height can be drawn.' }),
  };
}

export interface BesideRow { id: string; name: string; own: { text: string; missing: boolean }; other: { text: string; missing: boolean }; notes: string[] }
export type BesideTold = ReturnType<typeof besideOf>;
export function besideOf(own: FlightPage, other: FlightPage) {
  const days = [dayOf(own.flight.date), dayOf(other.flight.date)], same = days[0] === days[1], names: [string, string] = same ? [`${days[0]}, this flight`, `${days[1]}, the other`] : [days[0], days[1]], pages = [own, other];
  const row = (id: string, name: string, told: readonly { text: string | null; why: string }[]): BesideRow => {
    const [a, b] = told.map(({ text }) => ({ text: text ?? unknown, missing: text === null })), whys = told.map(({ text, why }) => (text === null ? why : null));
    return { id, name, own: a, other: b, notes: whys[0] !== null && whys[0] === whys[1] ? [`Both: ${whys[0]}`] : whys.flatMap((why, i) => (why === null ? [] : [`${names[i]}: ${why}`])) };
  };
  const missing = pages.flatMap(({ height }, i) => (highest(height) === null ? [`${names[i]}: the height is not known. ${whyOf(height.reason ?? 'notRecorded')}`] : []));
  return {
    names, heights: heightsOf(names, [own.height, other.height]),
    notes: [...missing, ...(pages.some(({ height }) => height.points.some((p, i) => p.gap || (i > 0 && p.feet === null))) ? ['Where a line breaks off, nothing was recorded.'] : [])],
    rows: [
      ...own.usual.measures.map(({ id }) => row(id, measures[id].name, pages.map(({ usual, flight }) => {
        const m = usual.measures.find((one) => one.id === id);
        return { text: m && m.value !== null ? measures[id].figure(m.value, flight.exact === true) : null, why: whyOf(m?.reason ?? null) };
      }))),
      row('stand', 'On stand', pages.map(({ account: { atStand, parts } }) => {
        const why = parts.find((p) => p.reason)?.reason;
        return { text: atStand === null ? null : lateBy(atStand, 'on time'), why: why ? whyNot(why) : LATER };
      })),
    ],
  };
}
