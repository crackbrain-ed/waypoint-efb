// What the flight's page shows, from the snapshot alone: one sentence, the values in their order, the buttons, the line, the online state
// and what is at work. Pure: the same snapshot gives the same drawing, and the only time is the snapshot's own.
import { screenStage, type ScreenStage } from '../flightScreen.ts';
import { runShort, runShown } from '../startRun.ts';
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { Activity } from './activity.ts';
import type { StageButtons } from './buttons.ts';
import { cruise } from './cruise.ts';
import type { LineModel } from './linePlace.ts';
import type { StageList } from './more.ts';
import type { StageNet } from './net.ts';
import type { StagePicture } from './picture.ts';
import type { StageSentence } from './sentence.ts';
import type { LastPlace, Page, StageValue } from './values.ts';

export interface StageDrawing {
  sentence: StageSentence | null;
  values: StageValue[];
  /** All that has no value of its own on the screen. The large value carries it; where no value is there it is the only way to it. */
  list: StageList;
  buttons: StageButtons;
  line: LineModel;
  /** The line in words and times, for the page to draw. */
  picture: StagePicture;
  net: StageNet;
  activity: Activity | null;
}
/** One that is not built here yet is drawn by the page of today. */
export type StageModel = { built: false; stage: ScreenStage } | ({ built: true; stage: ScreenStage } & StageDrawing);

const built: Partial<Record<ScreenStage, (s: Snapshot, page: Page) => StageDrawing>> = { cruise };

/**
 * What needs the pilot in cruise and has no place in the drawing yet. Today's page shows it, with its presses, so nothing is lost
 * meanwhile. The task that draws one takes its line away.
 */
const elsewhere = (s: Snapshot): boolean => [
  live.status(s) !== 'open' || !!live.interruption(s),
  !!live.asks(s)?.some((a) => a.state === 'current' || a.state === 'waiting'),
  // Off the network, by choice or not, and a controller's message.
  !!live.away(s) || !!live.offSince(s) || !!live.messages(s)?.length,
  !!live.altimeter(s)?.wrong,
  // The programs: a run that is not through, one that is missing, the notice of one, and the countdowns to a press or to closing them.
  runShown(live.starting(s)) || runShort(live.starting(s)), !!live.appNotices(s)?.length, !!live.trackerCountdown(s), !!live.closing(s),
  !['running', 'paused'].includes(live.sim(s)), live.recorder(s) === 'failed',
].some(Boolean);

export function stageModel(s: Snapshot, page: Page): StageModel {
  const stage = screenStage(s), draw = built[stage];
  return draw && !elsewhere(s) ? { built: true, stage, ...draw(s, page) } : { built: false, stage };
}

/** The snapshot's own time, for the age of what is old. */
export const nowOf = (s: Snapshot): string => live.now(s);

/** What the page hands back with the next snapshot, so that an aircraft that can't be placed is held where it was: the last place of this flight. */
export function remember(s: Snapshot, m: StageModel, before: LastPlace | null): LastPlace | null {
  const flight = live.flightId(s);
  if (!flight) return null;
  if (m.built && m.line.aircraft.placed) return { flight, at: m.line.aircraft.at };
  return before?.flight === flight ? before : null;
}
