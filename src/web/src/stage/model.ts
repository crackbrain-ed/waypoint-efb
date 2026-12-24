// What the flight's page shows, from the snapshot alone: one sentence, the values in their order, the buttons, the line, the online state
// and what is at work. Pure: the same snapshot gives the same drawing, and the only time is the snapshot's own.
import { screenStage, type ScreenStage } from '../flightScreen.ts';
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { Activity } from './activity.ts';
import type { StageButtons } from './buttons.ts';
import { cruise } from './cruise.ts';
import type { LineModel } from './linePlace.ts';
import type { StageNet } from './net.ts';
import type { StageSentence } from './sentence.ts';
import type { Page, StageValue } from './values.ts';

export interface StageDrawing {
  sentence: StageSentence | null;
  values: StageValue[];
  buttons: StageButtons;
  line: LineModel;
  net: StageNet;
  activity: Activity | null;
}
/** One that is not built here yet is drawn by the page of today. */
export type StageModel = { built: false; stage: ScreenStage } | ({ built: true; stage: ScreenStage } & StageDrawing);

const built: Partial<Record<ScreenStage, (s: Snapshot, page: Page) => StageDrawing>> = { cruise };

/**
 * Something the drawing has no place for yet: an open ask, the time away, a lost connection to the network, a controller's message, a sim
 * that sends nothing, a recorder that failed. Today's page shows it, with its presses, so nothing is lost meanwhile.
 */
const elsewhere = (s: Snapshot): boolean => live.status(s) !== 'open' || !!live.interruption(s) || !!live.away(s) || !!live.offSince(s)
  || !!live.asks(s)?.some((a) => a.state === 'current' || a.state === 'waiting') || !!live.messages(s)?.length
  || !['running', 'paused'].includes(live.sim(s)) || live.recorder(s) === 'failed';

export function stageModel(s: Snapshot, page: Page): StageModel {
  const stage = screenStage(s), draw = built[stage];
  return draw && !elsewhere(s) ? { built: true, stage, ...draw(s, page) } : { built: false, stage };
}
