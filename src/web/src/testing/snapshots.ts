import { readFileSync } from 'node:fs';
import './plugins.ts';
import type { Debrief, Insights, SetupView, Snapshot } from '../state.ts';

/** Snapshots that draw the flight screen. */
export const names = [
  'prepare', 'taxi-out', 'climb', 'climb-by-itself', 'cruise', 'descent', 'approach', 'taxi-in', 'on-stand', 'on-stand-sim-closed',
  'sim-silent', 'started-sim-off', 'connected-no-sample', 'ambiguous', 'interrupted-sim-closed', 'interrupted-restart', 'resume-waiting',
] as const;
/** Snapshots that draw the Start page. */
export const startNames = ['sim-off', 'start-empty', 'start-recent', 'start-no-store'] as const;
/** The SimBrief offline flight, by frame order. */
export const planNames = [
  'plan-make', 'plan-make-values', 'plan-make-cant-tell', 'plan-picked', 'plan-differs', 'plan-load-ask', 'plan-wrong-airport', 'plan-status-current', 'plan-status-other-flight', 'plan-loading',
  'plan-ready', 'plan-taxi-out', 'plan-climb', 'plan-cruise', 'plan-descent', 'plan-approach', 'plan-taxi-in', 'plan-on-stand', 'plan-window-differs', 'plan-status-any2gsx-other', 'start-signed-out', 'plan-sign-in',
] as const;
/** The SimBrief and VATSIM flight, by frame order. */
export const vatsimNames = [
  'vatsim-make-plan',
  'vatsim-make-plan-values',
  'vatsim-submit',
  'vatsim-submit-no-link',
  'vatsim-filed',
  'vatsim-differs',
  'vatsim-other-callsign',
  'vatsim-ready',
  'vatsim-briefing',
  'vatsim-briefing-no-atis',
  'vatsim-connect',
  'vatsim-connect-no-callsign',
  'vatsim-connected',
  'vatsim-taxi-out',
  'vatsim-taxi-out-connect',
  'vatsim-climb-low-connect',
  'vatsim-climb',
  'vatsim-cruise',
  'vatsim-descent',
  'vatsim-approach',
  'vatsim-taxi-in',
  'vatsim-on-stand',
  'vatsim-disconnect',
  'vatsim-unknown',
] as const;
/** The vAMSYS flight: booking, Pegasus asks. */
export const vamsysNames = [
  'vamsys-book', 'vamsys-book-offline', 'vamsys-jumpseat', 'vamsys-submit', 'vamsys-refresh', 'vamsys-aircraft-differs',
  'vamsys-pegasus-start', 'vamsys-pegasus-amber', 'vamsys-complete',
  'vamsys-window-working', 'vamsys-window-stopped', 'vamsys-window-booked',
] as const;
/** The real flight of the booked route, as the core answered. Placed without a frame. */
export const twinNames = ['twin-found', 'twin-earlier-day', 'twin-none', 'twin-cant-tell', 'twin-adsblol', 'twin-taxi-out'] as const;
/** A landed flight after MSFS closed. Placed without a frame, so no frame is compared with these. */
export const closingNames = ['closing-countdown', 'closing-left-open'] as const;
/** The flight whose Pegasus wayPoint handles. Placed without a frame, so no frame is compared with these. */
export const pegasusNames = [
  'pegasus-unproven', 'pegasus-complete-countdown', 'pegasus-submit-countdown', 'pegasus-send', 'pegasus-cant-tell',
] as const;
/** The programs starting after Start, one of them not coming, and the run over with its ask. */
export const startingNames = ['starting-tools', 'starting-one-failed', 'starting-ask', 'starting-just-fly',
  'starting-held-after-restart', 'starting-stopped-halfway', 'starting-gone', 'starting-sim-admin', 'starting-one-refused', 'starting-failed-sim-closed'] as const;
/** Stepped away from VATSIM in cruise. Placed without a frame, so no frame is compared with it. */
export const awayNames = ['vatsim-away'] as const;
/** wayPoint at work, one for each state that no other has. Placed without a frame, so no frame is compared with these. */
export const activityNames = [
  'vamsys-window-opening', 'vamsys-window-finding', 'vamsys-window-form-opening', 'vamsys-window-setting', 'vamsys-window-checking', 'vamsys-window-pressed',
  'plan-window-working', 'plan-window-pressed', 'plan-window-reading', 'vatsim-file-checking', 'vatsim-file-working', 'vatsim-file-pressed',
  'vatsim-connect-countdown', 'vatsim-connect-sent', 'pegasus-complete-pressed',
] as const;
/** A changed app asked about: on a flight and on Start. Placed without a frame, so no frame is compared with these. */
export const appNames = ['app-changed', 'app-changed-start'] as const;
export const setupNames = [
  'apps',
  'welcome', 'scenarios', 'found', 'identifier', 'identifier-skipped', 'done', 'done-skipped', 'connections', 'connections-change',
  'connections-skipped', 'vatsim-found', 'vatsim-identifier', 'vatsim-identifier-skipped', 'vatsim-done', 'vatsim-done-skipped', 'vatsim-connections',
  'vamsys-identifier', 'vamsys-identifier-skipped', 'vamsys-connections', 'vamsys-connections-pegasus', 'vamsys-done', 'connections-make-plan',
  'vamsys-connections-book',
] as const;
export type Name = (typeof names)[number] | (typeof startNames)[number] | (typeof planNames)[number] | (typeof vatsimNames)[number] | (typeof vamsysNames)[number] | (typeof closingNames)[number] | (typeof pegasusNames)[number] | (typeof startingNames)[number] | (typeof appNames)[number] | (typeof awayNames)[number] | (typeof twinNames)[number] | (typeof activityNames)[number];

/** A fresh copy of what the core sends at that moment of the example flight (tests/WayPoint.Tests/StageSnapshotTests.cs). */
export const load = (name: Name): Snapshot => fixture(`snapshots/${name}`);

export const loadDebrief = (name: 'example' | 'cant-tell' | 'example-plan' | 'example-vatsim' | 'example-away' | 'scored' | 'first'): Debrief => fixture(`debriefs/${name}`);

export const loadInsights = (name: 'none' | 'one' | 'four' | 'full' | 'imported' | 'full-imported'): Insights => fixture(`insights/${name}`);

export const loadSetup = (name: (typeof setupNames)[number]): SetupView => fixture(`setup/${name}`);

const fixture = (path: string) => JSON.parse(readFileSync(new URL(`../../../../tests/fixtures/${path}.json`, import.meta.url), 'utf8'));

/** A flight in cruise with the countdown to its report, which the new pages do not draw yet: it has the page of today. */
export const ofToday = (): Snapshot => { const s = load('vatsim-cruise'); s.pegasus = { flightId: s.flight!.id, step: 'complete', round: 1, secondsLeft: 8 }; return s; };
