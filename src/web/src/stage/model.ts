// What the flight's page shows, from the snapshot alone: one sentence, the values in their order, the buttons, the line, the online state
// and what is at work. Pure: the same snapshot gives the same drawing, and the only time is the snapshot's own.
import { overFlight } from '../planScreen.ts';
import { screenStage, type ScreenStage } from '../flightScreen.ts';
import { runShort, runShown } from '../startRun.ts';
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { Activity } from './activity.ts';
import type { StageButton, StageButtons } from './buttons.ts';
import { nearLanding, type StageAtc } from './atc.ts';
import { climb } from './climb.ts';
import { cruise } from './cruise.ts';
import { approach, descent } from './descent.ts';
import { awayElsewhere } from './dropped.ts';
import type { LineModel } from './linePlace.ts';
import type { StageList } from './more.ts';
import type { StageNet } from './net.ts';
import type { StagePicture } from './picture.ts';
import type { StageSentence } from './sentence.ts';
import { prepare } from './stand.ts';
import { taxiIn, taxiOut } from './taxi.ts';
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
  !!live.asks(s)?.some((a) => a.state === 'current' || a.state === 'waiting'),
  // Off the network by choice, and the steps of the way back.
  awayElsewhere(s),
  !!live.altimeter(s)?.wrong,
  // The programs: a run that is not through, one that is missing, and the countdown to a press. A notice of one and the closing of them stand over the head (around.ts).
  runShown(live.starting(s)) || runShort(live.starting(s)), !!live.trackerCountdown(s),
].some(Boolean) || (screenStage(s) === 'prepare' && atStand(s));
/** Before it moves: what differs from the plan, a plan that is not read as it is now, a tracker that does not track, and a sim without an aircraft. */
const atStand = (s: Snapshot): boolean => [
  !!overFlight(s), !!live.checks(s)?.some((c) => c.state === 'differs'), !!live.trackerIdle(s), !live.simHasFlight(s),
  live.planRead(s)?.state === 'failed', !['current', undefined].includes(live.planRead(s)?.status?.state),
].some(Boolean);

export function stageModel(s: Snapshot, page: Page): StageModel {
  const stage = screenStage(s), draw = built[stage];
  return draw && !elsewhere(s) ? { built: true, stage, ...draw(s, page) } : { built: false, stage };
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
