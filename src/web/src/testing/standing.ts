// What stands around every page, drawn under jsdom for the scenes, the check of the maps and the tests.
import type { Snapshot } from '../state.ts';
import { act, createElement, createRoot, document, source, type Page } from './dom.ts';
import { openLine, tick, type Sent } from './line.ts';
import type { Standing } from './standingViews.ts';

export * from './standingViews.ts';

export interface Around { find: (selector: string) => HTMLElement; all: (selector: string) => HTMLElement[]; press: (id: string) => Promise<void>; again: (told: Snapshot, lost?: boolean) => void; sent: Sent[]; place: HTMLElement; reports: unknown[]; toasts: unknown[]; end: () => void }
/** The head with its lines, as every page draws it. No page stands under it: the page of a flight and of Start have their own tests. */
export async function openStanding({ told, lost = false, place = 'pc', page = 'start', scenario }: Standing): Promise<Around> {
  const { page: whole, sent, actions, end } = await openLine(told, { lock: { here: place } });
  whole.unmount();
  const { Lines } = await source('/src/pages/around/Lines.tsx'), { Head, HeadLines } = await source('/src/pages/Frame.tsx');
  const { ToastContext } = await source('/src/useToast.ts'), { ReportContext } = await source('/src/useReport.ts');
  const root = document.body.appendChild(document.createElement('div')), react = createRoot(root), reports: unknown[] = [], toasts: unknown[] = [];
  root.className = 'wl-root';
  const again = (now: Snapshot, gone = false) => act(() => react.render(createElement(ToastContext.Provider, { value: (t: unknown) => toasts.push(t) },
    createElement(ReportContext.Provider, { value: { open: (...a: unknown[]) => reports.push(a), crashSeen: () => {} } },
      createElement(HeadLines.Provider, { value: createElement(Lines, { told: now, lost: gone, place, page, scenario: scenario ?? now.setup.featured, actions }) }, createElement(Head, { told: now, lost: gone }))))));
  again(told, lost);
  const all = (selector: string) => [...document.querySelectorAll<HTMLElement>(selector)];
  const find = (selector: string) => all(selector)[0] ?? (() => { throw new Error(`no ${selector} in ${document.body.innerHTML}`); })();
  return {
    find, all, again, sent, place: root, reports, toasts, press: async (id) => { act(() => all(`[data-press="${id}"]`).at(-1)!.click()); await tick(); },
    end: () => { act(() => react.unmount()); root.remove(); end(); },
  };
}

/** The locked page. */
export const locked = (more: object = {}): Promise<{ page: Page; sent: Sent[]; end: () => void }> => openLine(null as unknown as Snapshot, { lock: { locked: true, pinSet: true, asksWaiting: 2, messagesWaiting: 1, ...more } });
