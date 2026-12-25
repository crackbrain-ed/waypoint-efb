// What stands around every page, as the scenes, the check of the maps and the tests are given it. Every name is an invented one.
import type { ClosingView, Snapshot } from '../state.ts';
import { act, createElement, createRoot, document, source, type Page } from './dom.ts';
import { openLine, tick, type Sent } from './line.ts';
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
export const newer = update('newer'), installing = update('installing'), ready = update('ready'), notThrough = update('newer', { failed: true }), byHand = update('newer', { inApp: false });
export const crashed = { crashedLastTime: true } as unknown as Partial<Snapshot>;

type Where = 'pc' | 'device';
export interface Standing { told: Snapshot; lost?: boolean; place?: Where; page?: 'start' | 'settings'; /** What is pressed to open its list. */ opens?: string }
/** The lines over the head, by the view of their scene. */
export const standing: Record<string, Standing> = {
  lost: { told: start(), lost: true }, count: { told: start(closing('countdown', [], 30)) }, held: { told: start(closing('held')) },
  closing: { told: start(closing('closing', working)), opens: 'line.apps' }, left: { told: start(closing('left', leftOpen)) },
  app: { told: start(changed) }, 'app-phone': { told: start(changed), place: 'device' }, failed: { told: start(failed) }, backup: { told: start(noBackup) }, damaged: { told: start(damaged) },
  newer: { told: start(newer) }, notThrough: { told: start(notThrough) }, byHand: { told: start(byHand) }, installing: { told: start(installing) }, ready: { told: start(ready) }, crash: { told: start(crashed) },
  several: { told: start({ ...changed, ...noBackup, ...closing('closing', working), ...newer, ...crashed }), opens: 'line.more' }, clock: { told: start(), opens: 'head.time' },
};

export interface Around { find: (selector: string) => HTMLElement; all: (selector: string) => HTMLElement[]; press: (id: string) => Promise<void>; again: (told: Snapshot, lost?: boolean) => void; sent: Sent[]; place: HTMLElement; reports: unknown[]; toasts: unknown[]; end: () => void }
/** The head with its lines, as every new page draws it. No page stands under it: the page of a flight and of today's Start have their own tests. */
export async function openStanding({ told, lost = false, place = 'pc', page = 'start' }: Standing): Promise<Around> {
  const { page: whole, sent, actions, end } = await openLine(told, { lock: { here: place } });
  whole.unmount();
  const { Lines } = await source('/src/pages/around/Lines.tsx'), { Head, HeadLines } = await source('/src/pages/Frame.tsx');
  const { ToastContext } = await source('/src/useToast.ts'), { ReportContext } = await source('/src/useReport.ts');
  const root = document.body.appendChild(document.createElement('div')), react = createRoot(root), reports: unknown[] = [], toasts: unknown[] = [];
  root.className = 'wl-root';
  const again = (now: Snapshot, gone = false) => act(() => react.render(createElement(ToastContext.Provider, { value: (t: unknown) => toasts.push(t) },
    createElement(ReportContext.Provider, { value: { open: (...a: unknown[]) => reports.push(a), crashSeen: () => {} } },
      createElement(HeadLines.Provider, { value: createElement(Lines, { told: now, lost: gone, place, page, actions }) }, createElement(Head, { told: now, lost: gone }))))));
  again(told, lost);
  const all = (selector: string) => [...document.querySelectorAll<HTMLElement>(selector)];
  const find = (selector: string) => all(selector)[0] ?? (() => { throw new Error(`no ${selector} in ${document.body.innerHTML}`); })();
  return {
    find, all, again, sent, place: root, reports, toasts, press: async (id) => { act(() => all(`[data-press="${id}"]`).at(-1)!.click()); await tick(); },
    end: () => { act(() => react.unmount()); root.remove(); end(); },
  };
}

/** The locked page of the new look. */
export const locked = (more: object = {}): Promise<{ page: Page; sent: Sent[]; end: () => void }> => openLine(null as unknown as Snapshot, { lock: { locked: true, pinSet: true, asksWaiting: 2, messagesWaiting: 1, ...more } });
