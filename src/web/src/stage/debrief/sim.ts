// What the sim did to the flight besides flying it, one sentence each, and each take-off that was rejected. Nothing where there was none.
import type { Debrief, Figures, SimStretch } from '../../state.ts';
import { formatNumber, formatTime } from '../../wire/format.ts';
import { rateText } from '../values.ts';

function when({ from, to, broken }: Pick<SimStretch, 'from' | 'to'> & Partial<SimStretch>): string {
  const [first, last] = [formatTime(from), formatTime(to)];
  return first === last ? `at ${first}` : `${broken ? 'at times ' : ''}from ${first} to ${last}`;
}

/** A fact with its time, in the words of no verdict. */
export const rejectedLines = ({ rejected }: Debrief): { id: string; text: string }[] => (rejected ?? []).map(({ at, runway, topKt }) => {
  const more = [runway?.replace(/^Runway/, 'runway'), topKt === null ? null : `top speed ${formatNumber(topKt)} kt`].filter(Boolean).map((x) => `, ${x}`).join('');
  return { id: at, text: `Take-off rejected at ${formatTime(at)}${more}.` };
});

export const emergencyLines = ({ emergencies }: Debrief): { id: string; text: string }[] => (emergencies ?? []).map(({ from, to }) => ({
  id: `emergency ${from}`, text: to ? `Emergency ${when({ from, to })}.` : `Emergency from ${formatTime(from)}. wayPoint did not see its end.`,
}));

export const slewLine = ({ slew }: Figures): string | null => (slew ? `Slew was on ${when(slew)}.` : null);
const rateLine = ({ simRate: r }: Figures): string | null => (r ? `The sim ran at ${r.varied ? 'up to ' : ''}${rateText(r.rate)} ${when(r)}.` : null);

/** @param above The slew stands over the countdown of the report, and is not said again. */
export const simLines = (f: Figures, above: boolean): { id: string; text: string }[] => [above ? null : slewLine(f), rateLine(f)].flatMap((text) => (text ? [{ id: text, text }] : []));
