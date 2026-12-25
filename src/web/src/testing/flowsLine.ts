// The Flows page of the new look under jsdom, with a core of the test's that answers what is read. What is saved waits in `sent`.
import type { LockState } from '../answer.ts';
import type { PluginCatalogue, SetupView } from '../state.ts';
import { document, type Page } from './dom.ts';
import { flowsViews, type FlowsView } from './flowsViews.ts';
import { openLine, tick } from './line.ts';

export interface FlowsCore { view: SetupView; catalogue: PluginCatalogue; fails?: { setup?: Response; plugins?: Response }; reads: string[]; gets?: Record<string, () => unknown> }
export const step = (page: Page, id: string) => page.find(`.wl-step-list__step[data-step="${id}"]`);
export const row = (page: Page, name: string): HTMLElement => {
  const found = page.all('.wl-app-rows__app').find((r) => r.querySelector('.wl-app-rows__name')!.textContent!.startsWith(name));
  if (!found) throw new Error(`no app ${name}: ${page.all('.wl-app-rows__name').map((n) => n.textContent).join(', ')}`);
  return found;
};

export async function openFlowsPage(told: FlowsView = flowsViews.line(), { lock, lost, gets, fails }: { lock?: Partial<LockState>; lost?: boolean; gets?: Record<string, () => unknown>; fails?: FlowsCore['fails'] } = {}) {
  const holds: FlowsCore = { view: told.view, catalogue: told.catalogue, fails, reads: [] };
  const read = (what: 'setup' | 'plugins', now: () => unknown) => () => { holds.reads.push(what); return holds.fails?.[what]?.clone() ?? now(); };
  // The flow that is looked at is the one that was flown last.
  told.snapshot.setup.featured = told.scenario;
  const opened = await openLine(told.snapshot, { lock: { here: told.device ? 'device' : 'pc', ...lock }, lost, setup: () => holds.view,
    gets: { '/api/setup': read('setup', () => holds.view), '/api/plugins?with=page': read('plugins', () => holds.catalogue), ...(told.found && { '/api/apps/choices?from=installed': () => ({ apps: told.found }) }), ...gets } }), { page } = opened;
  page.click(page.button('Flows'));
  for (let i = 0; i < 100 && !page.all('.wl-page-flows').length; i++) await tick();
  for (let i = 0; i < 300 && !page.all('.wl-step-list__step, .wl-page-flows__problem').length; i++) await tick();
  await tick();
  const press = async (selector: string) => { page.click(page.find(selector)); await tick(); };
  if (told.step) await press(`[data-step="${told.step}"] [data-press="flows.step.open"]`);
  if (told.app) await press(`[data-opens="${told.app}"]`);
  if (told.found) await press('[data-press="flows.add.open"]');
  return { ...opened, holds, press };
}
export const dialog = () => document.querySelector<HTMLElement>('.wl-dialog');
export { tick };
