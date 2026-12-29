// The page of "Did the briefing hold?": the wind of the last flight as it was told and as it was met, and the flights with a storm or rough air.
// What was told and what came is the core's (Insights/ToldAndMet.cs). A side that can't be told is said, and never counts as "no".
import { dayText } from '../../insights.ts';
import { TRY_AGAIN } from '../../phrases.ts';
import type { AnswerOf, FlightPage, Insights, Reason, ToldPage, ToldSide } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';
import { whyNot } from './slip.ts';

/** One value of a flight in a table, and the table. */
export interface Cell { text: string; under?: string; strong?: boolean; quiet?: boolean }
export interface FlightTable { label: string; head: string[]; rows: { id: string; name: string; beside?: string; under?: string; cells: Cell[] }[]; least: number }

const LATER = 'It is still being worked out.', UNKNOWN = 'not known';
export const toldWords = {
  weather: 'Storms and rough air', unread: "The wind of this flight was not read.", again: TRY_AGAIN,
};
const whyOf = (reason: Reason | null) => (reason ? whyNot(reason) : LATER);
export const alongText = (kt: number) => (Math.round(kt) ? `${Math.abs(Math.round(kt))} kt ${kt > 0 ? 'behind' : 'ahead'}` : 'none');

/** One of the two on one flight. What came without being told is said as clearly as what was told and did not come. */
export function toldCell({ value: told, reason: whyTold }: ToldSide, { value: met, reason: whyMet }: ToldSide): Cell {
  if (told === null && met === null) {
    if (whyTold === 'notKept' && whyMet === 'notKept') return { text: 'not kept', quiet: true };
    return { text: UNKNOWN, under: [...new Set([whyOf(whyTold), whyOf(whyMet)])].join(' '), quiet: true };
  }
  if (told === null) return { text: met ? 'came' : 'did not come', under: whyTold === 'notKept' ? 'What was told was not kept.' : `What was told is not known. ${whyOf(whyTold)}`, ...(met ? { strong: true } : { quiet: true }) };
  if (met === null) return { text: told ? 'told' : 'not told', under: `wayPoint doesn't know if it came. ${whyOf(whyMet)}`, ...(!told && { quiet: true }) };
  if (told) return { text: met ? 'told, came' : 'told, did not come', strong: true };
  return met ? { text: 'not told, came', strong: true } : { text: 'none told, none came', quiet: true };
}

export interface WeatherDrawn { title: string; sub: string; table: FlightTable | null }
export function weatherDrawn({ flights, of }: ToldPage, { count }: Pick<AnswerOf<'told'>, 'count'>, view: Insights): WeatherDrawn {
  const last = of === 1 ? 'the last flight' : `the last ${of}`, counted = count > 1 ? `The answer counts all ${formatNumber(count)} flights that kept a briefing. ` : '';
  const rows = [...flights].reverse().map(({ id, date, from, to, weather: w }) => ({ id, name: dayText(date, view.today), beside: `${from ?? 'not known'} to ${to ?? 'not known'}`, cells: [toldCell(w.stormTold, w.stormMet), toldCell(w.roughTold, w.roughMet)] }));
  return {
    title: toldWords.weather, table: rows.length ? { label: toldWords.weather, head: ['Flight', 'Storm at landing', 'Rough air on the way'], rows, least: 560 } : null,
    sub: rows.length ? `${counted}${of === 1 ? 'Here is the last flight.' : `Here are those of ${last} with a storm or rough air, told or met.`}` : of === 1 ? 'The last flight is not known to have had a storm or rough air, told or met.' : `${counted}None of ${last} is known to have had a storm or rough air, told or met.`,
  };
}

export interface WindDrawn {
  title: string; says: string[];
  lines: { label: string; words: Record<'over' | 'under' | 'unit' | 'from' | 'to', string>; head: [string, string, string]; signs: { told: string; met: string }; empty: string; points: { name: string; nm: number; told: number | null; met: number | null; toldText: string; metText: string }[] };
}
export const windTitle = (id: string, view: Insights) => { const row = view.logbook.find((r) => r.id === id); return `Wind on the way, ${!row || row === view.logbook[0] ? 'last flight' : dayText(row.date, view.today)}`; };

/** What the wind that was not in the plan gave or cost, by the core's own account of the air time. */
function minutesSay({ account }: FlightPage): string {
  const air = account.parts.find((p) => p.id === 'air'), wind = air?.inside.find((p) => p.id === 'wind')?.shown ?? null;
  if (wind === null) return `wayPoint doesn't know what it did to the air time.${air?.whole ? ` ${air.whole === 'goAround' ? 'There was a go-around in it.' : whyNot(air.whole)}` : ''}`;
  return wind ? `That ${wind < 0 ? 'gave' : 'cost'} ${Math.abs(wind)} min${wind < 0 ? ' back' : ''}.` : 'That changed the air time by less than a minute.';
}
function windSays(page: FlightPage): string[] {
  const { wind: { told, met, ofOneWay, reason } } = page;
  if (told.value === null && met.value === null) return [...new Set([reason, told.reason, met.reason].filter((r) => r !== null).map(whyOf))];
  if (told.value === null) return [`Met ${alongText(met.value!)}. What was told is not known. ${whyOf(reason ?? told.reason)}`];
  if (met.value === null) return [`Told ${alongText(told.value)}. wayPoint doesn't know what was met. ${whyOf(met.reason)}`];
  if (!ofOneWay) return ['What was told and what was met are averages of different ways, so they are not set side by side.'];
  return [`Told ${alongText(told.value)}, met ${alongText(met.value)}. ${minutesSay(page)}`];
}
export function windDrawn(page: FlightPage, view: Insights): WindDrawn {
  const { flight: { id, from: start }, wind: { points } } = page, title = windTitle(id, view), text = (kt: number | null) => (kt === null ? UNKNOWN : alongText(kt)), from = start ?? 'take-off';
  return {
    title, says: windSays(page),
    lines: {
      label: `${title}, told and met.`, words: { over: 'behind', under: 'ahead', unit: 'kt', from, to: `${formatNumber(Math.round(points.at(-1)?.nm ?? 0))} NM` }, head: ['Point', 'Told', 'Met'],
      signs: { told: 'told in the plan', met: 'met' }, empty: "The wind along the way can't be drawn.",
      points: points.map(({ ident, nm, toldKt, metKt }) => ({ name: ident, nm, told: toldKt, met: metKt, toldText: text(toldKt), metText: text(metKt) })),
    },
  };
}
