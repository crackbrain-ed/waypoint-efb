// What lies over the page, by the views of its scene (around): the snapshot, and what a pilot presses for it. The first press is always "More".
import type { Snapshot } from '../state.ts';
import { dispatchViews } from './dispatchViews.ts';
import { load } from './snapshots.ts';

/** As wide as a callsign can be: the longest there is, in the widest letters. */
export const WIDEST = 'WWW88WW';
export const wide = () => { const s = load('vatsim-cruise'); s.flight!.plan!.callsign = WIDEST; return s; };
/** Of an airline, so with a tracker. */
export const booked = () => { const s = load('vatsim-cruise'); s.flight!.start!.scenario = 'vamsysVatsim'; return s; };
/** The service of the real flights did not accept the saved key. */
export const refusedKey = () => { const s = load('twin-taxi-out'); s.flight!.twin = { ...load('twin-cant-tell').flight!.twin!, why: 'badKey' }; return s; };

/** What the core says to a cancel that came too late. */
export const TOO_LATE = { error: { code: 'not-cancellable', message: "This flight can't be cancelled: it has left its stand, or wayPoint doesn't know if it has. End it instead." } };
export interface MoreView { told: () => Snapshot; pinSet?: boolean; /** Pressed one after the other, in what "More" opens. */ then?: string[]; /** The last press is refused with this. */ refusal?: object }
export const moreViews: Record<string, MoreView> = {
  more: { told: wide, pinSet: true }, asks: { told: wide, pinSet: true, then: ['more.asks'] }, apps: { told: () => load('cruise'), then: ['more.apps'] }, record: { told: () => load('vatsim-cruise'), then: ['more.record'] }, before: { told: () => load('plan-make') },
  real: { told: () => load('twin-adsblol') }, key: { told: refusedKey }, counting: { told: () => load('closing-countdown'), then: ['more.record'] },
  end: { told: booked, then: ['more.end'] }, cancel: { told: () => load('starting-tools'), then: ['more.cancel'] },
  // This flight's booking was pressed and has no answer.
  cancelPressed: { told: () => dispatchViews.looked()[0], then: ['more.cancel'] }, refused: { told: () => load('starting-tools'), then: ['more.cancel', 'more.cancel'], refusal: TOO_LATE },
};
/** What is typed into the report. */
export const REPORTED = { title: 'The line stops', text: 'After take-off the line did not move.' };
