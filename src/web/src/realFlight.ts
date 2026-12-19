// The debrief's real-flight panel in words: what the button says, and the facts of the real flight. Never a guess.
import type { RealDebrief, RealSummary } from './state.ts';
import { CANT_TELL } from './twin.ts';

export interface CompareButton { label: string; disabled: boolean; reason: string | null }

/** The button names its cost. Once compared it is gone; with nothing to fetch it is off, and says why. */
export function compareButton(real: RealDebrief): CompareButton | null {
  const { state, credits } = real.compare;
  if (state === 'done') return null;
  const cost = credits > 0 ? `${credits} credits` : 'free';
  const label = `Compare with the real flight (${cost})`;
  if (state === 'available') return { label, disabled: false, reason: null };
  return {
    label, disabled: true,
    reason: state === 'cantTell' ? "No aircraft was seen live on this route, so there is no trace to compare with: can't tell." : 'There is no track to fetch for this flight.',
  };
}

const clock = (at: string | null) => (at ? `${new Date(at).toISOString().slice(11, 16)}Z` : CANT_TELL);
const minutes = (m: number | null) => (m === null ? CANT_TELL : `${Math.round(m)} min`);

/** The facts of the full summary; every one the summary did not give reads "can't tell". Empty before it was fetched. */
export function summaryFacts(summary: RealSummary | null | undefined): { name: string; value: string }[] {
  if (!summary) return [];
  return [
    { name: 'Took off', value: clock(summary.takeOffAt) },
    { name: 'Landed', value: clock(summary.landedAt) },
    { name: 'Runways', value: summary.runwayOff || summary.runwayOn ? `${summary.runwayOff ?? CANT_TELL} to ${summary.runwayOn ?? CANT_TELL}` : CANT_TELL },
    { name: 'Distance', value: summary.distanceNm === null ? CANT_TELL : `${Math.round(summary.distanceNm)} nm` },
    { name: 'In the air', value: minutes(summary.airMinutes) },
  ];
}
