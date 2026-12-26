// What stands around every page, as the core tells it, by the views of the gallery's scenes. Every name is an invented one.
import type { ClosingView, Snapshot } from '../state.ts';
import { unsaved } from './missingViews.ts';
import { load } from './snapshots.ts';

const tracker = { id: 'own.1', name: 'Example Tracker' }, weather = { id: 'own.2', name: 'Example Weather' };
export const start = (more: Partial<Snapshot> = {}): Snapshot => ({ ...load('app-changed-start'), appNotices: undefined, ...more } as Snapshot);
export const closing = (state: ClosingView['state'], tools: ClosingView['tools'] = [], secondsLeft: number | null = null): Partial<Snapshot> => ({ closing: { state, round: 3, secondsLeft, tools } });
export const working: ClosingView['tools'] = [{ ...tracker, state: 'closing', why: null }, { ...weather, state: 'waiting', why: 'notReported' }] as ClosingView['tools'];
export const leftOpen: ClosingView['tools'] = [{ ...weather, state: 'leftOpen', why: 'stillOpen' }] as ClosingView['tools'];
export const changed: Partial<Snapshot> = { appNotices: [{ key: 'n1', id: tracker.id, name: tracker.name, kind: 'changed' }] } as Partial<Snapshot>;
export const failed: Partial<Snapshot> = { appNotices: [{ key: 'n2', id: tracker.id, name: tracker.name, kind: 'failed', why: 'needsAdmin' }] } as Partial<Snapshot>;
export const noBackup = { backup: { state: 'failed', why: 'noRoom', flight: 'XAMPLE1' } } as unknown as Partial<Snapshot>;
export const damaged = { backup: { state: 'damaged', at: '2026-01-09T20:00:00Z', flights: 12 } } as unknown as Partial<Snapshot>;
const update = (state: string, more: object = {}) => ({ update: { state, version: '1.2.0', inApp: true, prompt: true, ...more } }) as unknown as Partial<Snapshot>;
export const newer = update('newer'), installing = update('installing'), ready = update('ready'), notThrough = update('newer', { failed: true, inApp: false }), byHand = update('newer', { inApp: false });
export const crashed = { crashedLastTime: true } as unknown as Partial<Snapshot>;

type Where = 'pc' | 'device';
export interface Standing { told: Snapshot; lost?: boolean; place?: Where; page?: 'start' | 'settings'; /** What is pressed to open its list. */ opens?: string }
/** The lines over the head, by the view of their scene. */
export const standing: Record<string, Standing> = {
  lost: { told: start(), lost: true }, 'lost-unsaved': { told: unsaved(start()), lost: true }, count: { told: start(closing('countdown', [], 30)) }, held: { told: start(closing('held')) },
  closing: { told: start(closing('closing', working)), opens: 'line.apps' }, left: { told: start(closing('left', leftOpen)) },
  app: { told: start(changed) }, 'app-phone': { told: start(changed), place: 'device' }, failed: { told: start(failed) }, backup: { told: start(noBackup) }, damaged: { told: start(damaged) },
  newer: { told: start(newer) }, notThrough: { told: start(notThrough) }, byHand: { told: start(byHand) }, installing: { told: start(installing) }, ready: { told: start(ready) }, crash: { told: start(crashed) },
  several: { told: start({ ...changed, ...noBackup, ...closing('closing', working), ...newer, ...crashed }), opens: 'line.more' }, clock: { told: start(), opens: 'head.time' },
};

/** An interrupted flight, by the view of its scene: the snapshot, whether the core is lost, and what is pressed to open its list or its question. */
export const interruptedViews = {
  interrupted: { told: 'interrupted-sim-closed' }, restart: { told: 'interrupted-restart' }, known: { told: 'interrupted-sim-closed', opens: 'more.value' },
  end: { told: 'interrupted-restart', opens: 'int.ask' }, waiting: { told: 'resume-waiting' }, silent: { told: 'interrupted-sim-closed', lost: true },
} satisfies Record<string, { told: Parameters<typeof load>[0]; lost?: boolean; opens?: string }>;
