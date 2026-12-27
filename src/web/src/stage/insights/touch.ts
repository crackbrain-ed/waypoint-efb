// A landing in words, the same in every tab of the Logbook: the G at touchdown leads with its word, the rate stands beside it. Without a G the
// rate leads with where it stands in the pilot's band. The word of a G is the core's: it knows the limit of the type.
import type { Band, LandingLimit, LogRow } from '../../state.ts';
import { formatNumber } from '../../wire/format.ts';

/** A good landing. Under it a landing is soft, over it firm; from the limit of its type it is hard. */
export const GOOD: Band = { from: 1.2, to: 1.5 };

export type Landed = Pick<LogRow, 'g' | 'word' | 'rate'>;
export interface Touch {
  by: 'g' | 'rate';
  figure: string;
  unit: string;
  /** "good", or without a G "in your band". */
  word: string;
  /** The rate beside a G. */
  rate: string | null;
  /** Soft or good, or in the band: a filled point. */
  held: boolean;
}

/** Beside its figure where the landing leads: "G, a good landing". */
export const leadUnit = ({ by, word }: Touch): string => (by === 'g' ? `G, a ${word} landing` : `ft/min, ${word}`);

const rateText = (rate: number) => formatNumber(Math.round(rate));

/** Null: neither was recorded. */
export function touchOf({ g, word, rate }: Landed, band: Band): Touch | null {
  if (g !== null && word !== null) return { by: 'g', figure: g.toFixed(2), unit: 'G', word, rate: rate === null ? null : `${rateText(rate)} ft/min`, held: word === 'soft' || word === 'good' };
  if (rate === null) return null;
  const held = rate >= band.from && rate <= band.to;
  return { by: 'rate', figure: rateText(rate), unit: 'ft/min', word: held ? 'in your band' : 'outside your band', rate: null, held };
}

/** A run is said from three landings on. `run` is the core's, and it ends with the newest landing: only there may it be said. */
export function runText(run: { now: number; longest: number } | null): string | null {
  if (!run || run.now < 3) return null;
  return `Soft or good ${run.now} times in a row.${run.now === run.longest ? " That's your longest run." : ''}`;
}

/** "Good, 150 ft/min. Soft or good 16 times in a row." `run` is given for the newest landing alone. */
export function landingSay(touch: Touch, run: { now: number; longest: number } | null = null): string {
  const said = `${touch.word[0].toUpperCase()}${touch.word.slice(1)}${touch.rate ? `, ${touch.rate}` : ''}.`;
  return [said, touch.by === 'g' && touch.held ? runText(run) : null].filter(Boolean).join(' ');
}

/** How a G is read and what it can't say. It stands wherever a G is shown. */
export const G_METHOD = 'G is the highest the sim reported from just before the main wheels touch to 2 seconds after, read at every sim frame. '
  + 'A real recorder takes 8 to 16 samples a second and can be off by up to 0.4 G. With more than 2 degrees of bank the figure reads low. It has not been held against a real recorder. '
  + 'Under 1.2 G a landing is soft, up to 1.5 G good, over it firm. Soft is not better than good: a long flare costs runway.';

const quality: Record<LandingLimit['quality'], string> = { official: 'an official source', good: 'a good source', medium: 'a source of medium quality', weak: 'a weak source', general: 'a general limit' };
/** From where a landing of a type is hard, and who says so. */
export const limitSay = (type: string, { g, source, quality: how, general }: LandingLimit): string =>
  (general ? `${type}: hard from ${g} G, a general limit, as wayPoint has no figure for this type (${source}).` : `${type}: hard from ${g} G (${source}, ${quality[how]}).`);
