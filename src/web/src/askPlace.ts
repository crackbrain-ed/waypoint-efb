// Where each ask and each step of a time away from VATSIM stands: the card, a step of the Dispatch ticket, or a word in the
// On VATSIM mark. One place each, typed on every id, so a new one fails the type check until it has a place. Pure.
import type { PlanPost } from './answer.ts';
import type { AskItem } from './asks.ts';
import type { AwayBar } from './away.ts';
import { stepOfAsk } from './dispatchRun.ts';
import type { ChainId } from './flyModel.ts';
import { ASK } from './oldNames.ts';
import { readingWords } from './reading.ts';
import type { AwayView } from './state.ts';

export type AskPlace = { at: 'card' } | { at: 'step'; step: ChainId } | { at: 'mark'; word: string };

/** Asks that a step of Dispatch holds while the ticket is up; the others are the pilot's own beside it. */
const inTicket: Record<AskItem['id'], boolean> = {
  sim: true, startRest: true, [ASK.startWeather]: true, startMsfs: true, [ASK.startClient]: true, [ASK.startTracker]: true,
  jumpseat: true, makePlan: true, submitFiling: true, loadAtOrigin: true, connect: true,
  [ASK.refresh]: false, [ASK.start]: false, [ASK.complete]: false, disconnect: false, away: false,
};

export function askPlace(item: AskItem, scenario: string | null | undefined, dispatching: boolean): AskPlace {
  if (!dispatching || !inTicket[item.id]) return { at: 'card' };
  // The jumpseat comes before the booking, and the aircraft is loaded while the programs start.
  const step = stepOfAsk(item, scenario) ?? (item.id === 'jumpseat' ? 'book' : 'start');
  return { at: 'step', step };
}

type AwayStep = AwayView['step'];
/** A step with nothing to press is one word in the mark; null: it is the card's, for as long as it offers a press. */
const markWord: Record<AwayStep, string | null> = {
  leaving: 'Leaving', checking: readingWords('markOnline'), connecting: 'Connecting', lookingForPlan: readingWords('markPlan'), planWaits: 'Waiting for your plan',
  planUnread: readingWords('markPlan'), filing: 'Filing your plan',
  askLeave: null, leaveByHand: null, away: null, taken: null, connectedAs: null, coordinate: null, observer: null, cantTellAtc: null,
  connectByHand: null, planChanged: null, planGone: null, planByHand: null, filingUnknown: null, back: null,
};

/** Away by choice is a quiet line in the mark, with Reconnect in its menu. */
export function awayPlace(step: AwayStep, bar: AwayBar): AskPlace {
  if (step === 'away' && bar.quiet) return { at: 'mark', word: 'Off' };
  const word = markWord[step];
  return word === null || bar.main || bar.others?.length ? { at: 'card' } : { at: 'mark', word };
}

/**
 * The presses that can't be taken back ask once more on the phone, where the card lies under the thumb. Looked up in the
 * core: a skipped or done ask does not come again (PlanFlow.Skip, Done), and a plan that was kept is not compared again
 * (PressAway, Keep), a search that was ended does not start again (End), and a plan filed on VATSIM stays filed (File). Step away, Disconnect now, Connect now and Stop can each be answered by the press that undoes them.
 */
export const asksAgain = (what: PlanPost): boolean => what.type === 'skip' || what.type === 'done' || (what.type === 'away' && ['keep', 'end', 'file'].includes(what.press));
