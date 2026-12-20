// What the flight page goes by: the stage it draws, the shapes of a value and a row, and what stands over the flight.
import { overFlight } from './planScreen.ts';
import type { Snapshot, StageId } from './state.ts';
import type { ReadingId } from './reading.ts';
import { stages } from './viewModel.ts';

export type ScreenStage = StageId | 'unknown' | 'resume';

/**
 * Waiting Resume, else On stand for a completed flight (it stays after the sim closes), else Prepare for a started
 * flight that has not moved, else the core's stage.
 */
export function screenStage(s: Snapshot): ScreenStage {
  if (s.flight?.interruption?.resumeWaiting) return 'resume';
  if (s.flight?.status === 'completed') return 'onStand';
  if (s.flight?.status === 'open' && s.flight.start && !s.flight.active) return 'prepare';
  return s.stage.id ?? 'unknown';
}

export type Text = { text: string; unit?: string };
export interface Measure { source: string; age?: string; stale: boolean; method: string; footer?: string }
export interface Vital {
  key: string; label: string; icon: string; value: Text[] | null; words?: true;
  state: 'ok' | 'stale' | 'unknown' | 'plan'; flag?: string; also?: string; plan?: string;
  /** What is being read for it just now: the sign stands before its plan line. */
  reading?: ReadingId;
  measure: Measure;
  /** A countdown whose time has passed: drawn amber, with the word late. */
  tone?: 'warning';
}
export interface AlsoRow {
  key: string; icon: string; label: string; value: string; note?: string; state?: 'stale' | 'plan' | 'unknown';
  /** A check: the value is its state word. */
  status?: 'ok' | 'waiting' | 'needs-you';
  /** It is marked amber. */
  warn?: boolean;
}
export interface AheadItem { icon: string; name: string; note: string; when?: string; min?: string; /** An ATC row, before the route's own. */ atc?: true }
/** A plan that is not the flight as it was typed, or a filing that is not the plan. */
export interface Section {
  title: string; sides: { label: string; icon: string; code: string; plain?: boolean }[]; line: string;
  actions: { what: 'useAirports' | 'open' | 'filingRead' | 'read'; words: string; disabled?: boolean }[];
}
export interface Screen {
  stage: ScreenStage;
  /** The completed flight is in the file. */
  saved: boolean;
  section: Section | null;
}

export function flightScreen(s: Snapshot): Screen {
  const stage = screenStage(s);
  const { flight, recorder } = s;
  return {
    stage,
    saved: stage === 'onStand' && recorder.state !== 'failed' && flight?.endedAt != null && recorder.lastSavedAt != null
      && Date.parse(recorder.lastSavedAt) >= Date.parse(flight.endedAt),
    section: stage === 'prepare' ? overFlight(s) : null,
  };
}

/** Asked while a started flight waits for a sim that isn't running, and the run of starting does not speak for it. */
export function simAsk(s: Snapshot): { flightId: string; title: string } | null {
  const f = s.flight;
  if (!f || f.status !== 'open' || !f.start || f.active || s.sim.state !== 'off' || f.starting?.coversSim) return null;
  return { flightId: f.id, title: `Start ${s.sim.lastName ?? 'MSFS 2024'}` };
}

export const stageSlug = (id: StageId): string | undefined => stages.find((x) => x.id === id)?.icon.slice('stage-'.length);
