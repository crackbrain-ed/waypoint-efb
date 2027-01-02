// What stands around every page, as the core tells it, by the views of the gallery's scenes. Every name is an invented one.
import type { ClosingView, Snapshot } from '../state.ts';
import { unsaved } from './missingViews.ts';
import { load } from './snapshots.ts';
import type { ScenarioId } from '../viewModel.ts';

const tracker = { id: 'own.1', name: 'Example Tracker' }, weather = { id: 'own.2', name: 'Example Weather' };
export const start = (more: Partial<Snapshot> = {}): Snapshot => ({ ...load('app-changed-start'), appNotices: undefined, ...more } as Snapshot);
export const closing = (state: ClosingView['state'], tools: ClosingView['tools'] = [], secondsLeft: number | null = null): Partial<Snapshot> => ({ closing: { state, round: 3, secondsLeft, tools } });
export const working: ClosingView['tools'] = [{ ...tracker, state: 'closing', why: null }, { ...weather, state: 'waiting', why: 'notReported' }] as ClosingView['tools'];
export const leftOpen: ClosingView['tools'] = [{ ...weather, state: 'leftOpen', why: 'stillOpen' }] as ClosingView['tools'];
/** Both run as administrator: the countdown with the setting on, and what is left with it off. */
export const asksWindows = (on = true): Snapshot => { const s = start(closing('countdown', [], 12)); s.closing!.administrator = [tracker, weather]; return { ...s, setup: { ...s.setup, ...(on && { closeAdministrators: true }) } }; };
export const refused: ClosingView['tools'] = [tracker, weather].map((t) => ({ ...t, state: 'leftOpen', why: 'refused', administrator: true }));
export const changed: Partial<Snapshot> = { appNotices: [{ key: 'n1', id: tracker.id, name: tracker.name, kind: 'changed' }] } as Partial<Snapshot>;
export const failed: Partial<Snapshot> = { appNotices: [{ key: 'n2', id: tracker.id, name: tracker.name, kind: 'failed', why: 'needsAdmin' }] } as Partial<Snapshot>;
export const noBackup = { backup: { state: 'failed', why: 'noRoom', flight: 'XAMPLE1' } } as unknown as Partial<Snapshot>;
export const damaged = { backup: { state: 'damaged', at: '2026-01-09T20:00:00Z', flights: 12 } } as unknown as Partial<Snapshot>;
const update = (state: string, more: object = {}) => ({ update: { state, version: '1.2.0', build: 1, inApp: true, prompt: true, ...more } }) as unknown as Partial<Snapshot>;
export const newer = update('newer'), installing = update('installing'), ready = update('ready'), notThrough = update('newer', { failed: true, inApp: false }), byHand = update('newer', { inApp: false });
/** Newer versions of so many invented apps, in this flow. */
export const appsOut = (many: number, flow = 'justFly'): Partial<Snapshot> => {
  const apps = [['Tracker', '1.4.0', '1.4.2'], ['Weather', '4.1.3', '4.1.4'], ['Charts', '2.9', '3.0'], ['Traffic', '26.1', '26.2'], ['Camera', '8.0.1', '8.1.0']].slice(0, many)
    .map(([name, installed, newest], n) => ({ id: `own.${n + 1}`, name: `Example ${name}`, installed, newest, told: false }));
  return { appUpdates: { apps, flows: { [flow]: apps.map((a) => a.id) } } };
};
const off = (name: string, section: string, plugin?: string, row?: string) => ({ name, section, ...(plugin && { plugin }), ...(row && { row }) });
/** What a damaged settings file has left off: a switch of a plugin and the phone's, and so many that the rest stand in a list. */
export const leftOff: Partial<Snapshot> = { leftOff: [off('Book for me with your airline', 'flows', 'airline', 'book'), off('Open wayPoint on my phone or tablet', 'phone')] };
export const leftOffMany: Partial<Snapshot> = { leftOff: [...leftOff.leftOff!, off('Connect Example Client for me', 'flows', 'chat', 'connect'), off('Close my apps when MSFS closes', 'flows', undefined, 'close'), off('Start with Windows', 'window')] };
export const otherHasHand = { hand: 'other' } as Partial<Snapshot>;
export const crashed = { crashedLastTime: true } as unknown as Partial<Snapshot>;

/** A dispatched flight whose sim went before off blocks. */
const atGate = (at: 'simGone' | 'longAgo' = 'simGone'): Snapshot => { const s = load('starting-tools'); return { ...s, closing: undefined, flight: { ...s.flight!, atGate: at } } as Snapshot; };
type Where = 'pc' | 'device';
export interface Standing { told: Snapshot; lost?: boolean; place?: Where; page?: 'start' | 'settings'; /** The flow chosen on Fly, where it is not the one flown last. */ scenario?: ScenarioId; /** What is pressed to open its list. */ opens?: string }
/** The lines over the head, by the view of their scene. */
export const standing: Record<string, Standing> = {
  lost: { told: start(), lost: true }, 'lost-unsaved': { told: unsaved(start()), lost: true }, count: { told: start(closing('countdown', [], 30)) }, held: { told: start(closing('held')) },
  closing: { told: start(closing('closing', working)), opens: 'line.apps' }, left: { told: start(closing('left', leftOpen)) },
  countAdministrator: { told: asksWindows() }, leftAdministrator: { told: start(closing('left', refused)) },
  tonight: { told: start({ closing: { state: 'asks', round: 3, secondsLeft: null, tools: [], stays: { booking: true, flightPlan: true, disconnects: true } } }) }, gate: { told: atGate(), page: 'settings' }, longAgo: { told: atGate('longAgo'), page: 'settings' },
  app: { told: start(changed) }, 'app-phone': { told: start(changed), place: 'device' }, failed: { told: start(failed) }, backup: { told: start(noBackup) }, damaged: { told: start(damaged) },
  leftOff: { told: start(leftOff) }, 'leftOff-phone': { told: start(leftOff), place: 'device' }, 'leftOff-many': { told: start(leftOffMany), opens: 'set.leftOff.list' },
  newer: { told: start(newer) }, notThrough: { told: start(notThrough) }, byHand: { told: start(byHand) }, installing: { told: start(installing) }, ready: { told: start(ready) }, crash: { told: start(crashed) },
  apps: { told: start(appsOut(5)) }, 'apps-phone': { told: start(appsOut(3)), place: 'device' }, 'apps-several': { told: start({ ...changed, ...appsOut(2), ...crashed }), opens: 'line.more' },
  several: { told: start({ ...changed, ...noBackup, ...closing('closing', working), ...newer, ...crashed }), opens: 'line.more' }, clock: { told: start(), opens: 'head.time' },
};

/** An interrupted flight, by the view of its scene: the snapshot, whether the core is lost, and what is pressed to open its list or its question. */
export const interruptedViews = {
  interrupted: { told: 'interrupted-sim-closed' }, restart: { told: 'interrupted-restart' }, known: { told: 'interrupted-sim-closed', opens: 'more.value' },
  end: { told: 'interrupted-restart', opens: 'int.ask' }, waiting: { told: 'resume-waiting' }, silent: { told: 'interrupted-sim-closed', lost: true },
} satisfies Record<string, { told: Parameters<typeof load>[0]; lost?: boolean; opens?: string }>;
