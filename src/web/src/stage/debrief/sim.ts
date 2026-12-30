// What the sim did to the flight besides flying it, one sentence each. Nothing where it did neither.
import type { Figures, SimStretch } from '../../state.ts';
import { formatTime } from '../../wire/format.ts';
import { rateText } from '../values.ts';

function when({ from, to, broken }: SimStretch): string {
  const [first, last] = [formatTime(from), formatTime(to)];
  return first === last ? `at ${first}` : `${broken ? 'at times ' : ''}from ${first} to ${last}`;
}

export const slewLine = ({ slew }: Figures): string | null => (slew ? `Slew was on ${when(slew)}.` : null);
const rateLine = ({ simRate: r }: Figures): string | null => (r ? `The sim ran at ${r.varied ? 'up to ' : ''}${rateText(r.rate)} ${when(r)}.` : null);

/** @param above The slew stands over the countdown of the report, and is not said again. */
export const simLines = (f: Figures, above: boolean): { id: string; text: string }[] => [above ? null : slewLine(f), rateLine(f)].flatMap((text) => (text ? [{ id: text, text }] : []));
