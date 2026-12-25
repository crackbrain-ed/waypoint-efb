// What the flight's page shows, from the snapshot alone: one sentence, the values in their order, the buttons, the line, the online state
// and what is at work. Pure: the same snapshot gives the same drawing, and the only time is the snapshot's own.
import { screenStage, type ScreenStage } from '../flightScreen.ts';
import { runShort, runShown } from '../startRun.ts';
import { ticketShown } from '../ticket.ts';
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { Activity } from './activity.ts';
import type { StageButton, StageButtons } from './buttons.ts';
import { nearLanding, type StageAtc } from './atc.ts';
import { climb } from './climb.ts';
import { waitsForStep } from './before.ts';
import { cruise } from './cruise.ts';
import { dispatch, withCall, withStep, type StageAsk, type StageQuestion } from './dispatch.ts';
import { approach, descent } from './descent.ts';
import type { LineModel } from './linePlace.ts';
import type { StageList } from './more.ts';
import type { StageNet } from './net.ts';
import type { StagePicture } from './picture.ts';
import type { StageSentence } from './sentence.ts';
import { prepare } from './stand.ts';
import { taxiIn, taxiOut } from './taxi.ts';
import { trackerSteps } from './step.ts';
import { untold } from './untold.ts';
import type { StageWays } from './ways.ts';
import type { LastPlace, Page, StageValue } from './values.ts';

export interface StageDrawing {
  sentence: StageSentence | null;
  values: StageValue[];
  /** All that has no value of its own on the screen. The large value carries it; where no value is there it is the only way to it. */
  list: StageList;
  /** What is one press away on each stop of the line, by its id. */
  stops: Record<string, StageList>;
  buttons: StageButtons;
  line: LineModel;
  /** The line in words and times, for the page to draw. */
  picture: StagePicture;
  net: StageNet;
  /** The station to call. Not there on an offline flight, and while a call or a lost connection says something else. */
  atc: StageAtc | null;
  /** A controller waits for an answer. */
  calls: boolean;
  /** Takes the messages away. While the connection is lost its place is in the list that has them. */
  clear: StageButton | null;
  ways: StageWays;
  activity: Activity | null;
  /** What is asked, or what wayPoint is at: its small steps, and the presses that have no button. */
  step?: StageAsk;
  /** What stands beside the sentence and hides nothing: a controller's call during a time away, while connected, and what is wrong with wayPoint itself. */
  over?: StageQuestion[];
  /** How much of the way between the airports of the foot is planned, 0 to 1, before the flight. */
  route?: number | null;
}
/** One that is not built here yet is drawn by the page of today. */
export type StageModel = { built: false; stage: ScreenStage } | ({ built: true; stage: ScreenStage } & StageDrawing);

const built: Partial<Record<ScreenStage, (s: Snapshot, page: Page) => StageDrawing>> = { prepare, taxiOut, climb, cruise, descent, approach, taxiIn, unknown: untold };

/**
 * What needs the pilot and has no place in the drawing yet. Today's page shows it, with its presses, so nothing is lost
 * meanwhile. The task that draws one takes its line away.
 */
const elsewhere = (s: Snapshot): boolean => [
  // Without a start and before anything moves there is no page of a flight.
  live.status(s) !== 'open' || !!live.interruption(s) || (!live.start(s) && !live.active(s)),
  !!live.altimeter(s)?.wrong,
  // The programs: a run that is not through, and one that is missing. One that is held for a step of Dispatch is that step's. A notice of one and the closing of them stand over the head (around.ts).
  !waitsForStep(s) && (runShown(live.starting(s)) || runShort(live.starting(s))),
  // The countdown to the report is the end's.
  !!live.trackerCountdown(s) && !trackerSteps.includes(live.trackerStep(s)!),
].some(Boolean);

export function stageModel(s: Snapshot, page: Page): StageModel {
  const stage = screenStage(s), draw = built[stage];
  if (!draw || elsewhere(s)) return { built: false, stage };
  const early = stage === 'prepare' && ticketShown(s) ? dispatch(s, page) : null;
  return { built: true, stage, ...withCall(early ?? withStep(s, page, draw(s, page))) };
}

/** The snapshot's own time, for the age of what is old. */
export const nowOf = (s: Snapshot): string => live.now(s);

/**
 * What the page hands back with the next snapshot, so that an aircraft that can't be placed is held where it was: the last place of this
 * flight, and that it has come near the landing.
 */
export function remember(s: Snapshot, m: StageModel, before: LastPlace | null): LastPlace | null {
  const flight = live.flightId(s);
  if (!flight) return null;
  const was = before?.flight === flight ? before : null, no = nearLanding(s, was), near: { near?: number } = no === null ? {} : { near: no };
  if (m.built && (m.line.aircraft.placed || (!was && no !== null))) return { flight, at: m.line.aircraft.at, ...near };
  return !was || was.near === near.near ? was : { flight, at: was.at, ...near };
}
