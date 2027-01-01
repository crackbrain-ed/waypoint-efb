// What the flight's page shows, from the snapshot alone: one sentence, the values in their order, the buttons, the line, the online state
// and what is at work. Pure: the same snapshot gives the same drawing, and the only time is the snapshot's own.
import { screenStage, type ScreenStage } from '../flightScreen.ts';
import { ticketShown } from '../ticket.ts';
import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';
import type { Activity } from './activity.ts';
import type { StageButton, StageButtons } from './buttons.ts';
import { nearLanding, type StageAtc } from './atc.ts';
import { climb } from './climb.ts';
import { cruise } from './cruise.ts';
import { dispatch, withCall, withStep, type StageAsk, type StageQuestion } from './dispatch.ts';
import { approach, descent } from './descent.ts';
import { withEnding } from './ending.ts';
import { withEmergency } from './emergency.ts';
import type { Ending } from './dialogs.ts';
import { heldView, viewKept } from './leg.ts';
import type { LineModel } from './linePlace.ts';
import type { StageList } from './more.ts';
import type { StageNet } from './net.ts';
import type { StagePicture } from './picture.ts';
import { withParked } from './parkedOff.ts';
import type { StageSentence } from './sentence.ts';
import { prepare } from './stand.ts';
import type { StageApp } from './starting.ts';
import { taxiIn, taxiOut } from './taxi.ts';
import { forksOf } from './fork.ts';
import { flown, withGoing, type GoingQuestion } from './going.ts';
import { withHung } from './interrupted.ts';
import { withLastReport, withTrackerGone } from './tracking.ts';
import { untold } from './untold.ts';
import { withMenu, type StageWays } from './ways.ts';
import type { LastPlace, Page, StageValue } from './values.ts';

export interface StageDrawing {
  sentence: StageSentence | null;
  values: StageValue[];
  /** All that has no value of its own on the screen. The large value carries it; where no value is there it is the only way to it. */
  list: StageList;
  /** Whose plan the plan's rows of every list are from, and when it was read. */
  planSource: string | null;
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
  /** The apps wayPoint starts, as signs under their stop, before and after they start. */
  apps?: StageApp[];
  /** What stands beside the sentence and hides nothing: a controller's call during a time away, while connected, and what is wrong with wayPoint itself. */
  over?: StageQuestion[];
  /** How much of the way between the airports of the foot is planned, 0 to 1, before the flight. */
  route?: number | null;
  /** The question whether it goes back or elsewhere stands in the sentence's place. */
  going?: GoingQuestion;
  /** While Dispatch runs: the flight that a press beside the step stops, after its question. */
  stop?: Ending | null;
  /** Nothing stands under the line: no airports, no weather, no notes. */
  bare?: true;
}
/** What is no stage of a flight that goes on is not built here. */
export type StageModel = { built: false; stage: ScreenStage } | ({ built: true; stage: ScreenStage } & StageDrawing);

const built: Partial<Record<ScreenStage, (s: Snapshot, page: Page) => StageDrawing | null>> = { prepare, taxiOut, climb, cruise, descent, approach, taxiIn, onStand: (s, page) => (live.staysOpen(s) ? taxiIn(s, page) : null), unknown: untold };

/** Without a start and before anything moves there is no page of a flight; one that ended or was interrupted has a page of its own. */
const elsewhere = (s: Snapshot): boolean => live.status(s) !== 'open' || !!live.interruption(s) || (!live.start(s) && !live.active(s));

export function stageModel(told: Snapshot, page: Page): StageModel {
  const s = flown(told), stage = screenStage(s), drawn = elsewhere(s) ? null : built[stage]?.(s, page);
  if (!drawn) return { built: false, stage };
  const early = stage === 'prepare' && ticketShown(s) ? dispatch(s, page) : null;
  const all = withEmergency(s, page, withLastReport(s, page, withTrackerGone(s, page, withGoing(s, page, withMenu(s, page, withCall(withHung(s, page, withParked(s, page, withEnding(s, page, early ?? withStep(s, page, drawn)))))))))), { picture } = all, { model } = picture, camera = heldView(s, model, all.line.fork, page.last);
  return { built: true, stage, ...all, picture: { ...picture, model: { ...model, camera } } };
}

/** The snapshot's own time, for the age of what is old. */
export const nowOf = (s: Snapshot): string => live.now(s);

/** Where in the flight the page is: its stage, on the ground the stop it is at, and how often it has left its line. None where the aircraft can't be placed. */
export function momentOf(s: Snapshot, stage: ScreenStage, { own, aircraft }: Pick<LineModel, 'own' | 'aircraft'>): { flight: string; stage: string } | null {
  const flight = live.flightId(s), on = stage === 'taxiOut' || stage === 'taxiIn' ? `${stage} ${own}` : stage, forks = forksOf(s);
  return flight && aircraft.placed ? { flight, stage: forks ? `${on} ${forks}` : on } : null;
}

/**
 * What the page hands back with the next snapshot, so that an aircraft that can't be placed is held where it was: the last place of this
 * flight, and that it has come near the landing.
 */
export function remember(s: Snapshot, m: StageModel, before: LastPlace | null): LastPlace | null {
  const flight = live.flightId(s);
  if (!flight) return null;
  const was = before?.flight === flight ? before : null, { forks, drawn } = was ?? {}, no = nearLanding(s, was), near: { near?: number } = no === null ? {} : { near: no };
  if (m.built && (m.line.aircraft.placed || (!was && no !== null))) return { flight, at: m.line.aircraft.at, view: viewKept(s, m.picture.model, was), ...near, ...(forksOf(s) && { forks: forksOf(s), drawn: m.picture.model.aircraft.at }) };
  return !was || was.near === near.near ? was : { ...was, flight, ...near, ...(forks && { forks, drawn }) };
}
