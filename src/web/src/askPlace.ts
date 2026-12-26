// Where each ask and each step of a time away from VATSIM stands: the card, a step of the Dispatch ticket, or a word in the
// On VATSIM mark. One place each, typed on every id, so a new one fails the type check until it has a place. Pure.
import type { PlanPost } from './answer.ts';
import type { AskItem } from './asks.ts';
import { stepOfAsk } from './dispatchRun.ts';
import type { ChainId } from './flyModel.ts';
import { ASK } from './oldNames.ts';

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

/**
 * The presses that can't be taken back ask once more on the phone, where the card lies under the thumb. Looked up in the
 * core: a skipped or done ask does not come again (PlanFlow.Skip, Done), and a plan that was kept is not compared again
 * (PressAway, Keep), a search that was ended does not start again (End), and a plan filed on VATSIM stays filed (File). Step away, Disconnect now, Connect now and Stop can each be answered by the press that undoes them.
 */
export const asksAgain = (what: PlanPost): boolean => what.type === 'skip' || what.type === 'done' || (what.type === 'away' && ['keep', 'end', 'file'].includes(what.press));
