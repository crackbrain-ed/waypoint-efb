// The Settings page under jsdom, with a core of the test's that answers what is read. What is saved waits in `sent`.
import type { LockState } from '../answer.ts';
import type { PluginCatalogue, SetupView, Snapshot } from '../state.ts';
import { document, type Options, type Page } from './dom.ts';
import { type } from './flows.ts';
import { openLine, tick } from './line.ts';
import { catalogueFor } from './plugins.ts';
import { others, type Others } from './settingsOthers.ts';
import { load, loadSetup } from './snapshots.ts';

export interface Core { view: SetupView; catalogue: PluginCatalogue; /** In place of an answer. */ fails?: Partial<Record<'setup' | 'plugins' | keyof Others, Response>>; reads: string[]; others?: Others }
/** What was copied last. */
export const board: { text: string | null } = { text: null };
Object.defineProperty(navigator, 'clipboard', { value: { writeText: (text: string) => { board.text = text; return Promise.resolve(); } }, configurable: true });
/** What the core holds. A test changes it between two answers. */
export const core = (view: SetupView = loadSetup('done'), catalogue?: PluginCatalogue, snapshot?: Snapshot, onDevice = false): Core =>
  ({ view, catalogue: catalogue ?? catalogueFor(view, snapshot?.sessions, onDevice), reads: [] });

export async function openSettings({ snapshot = load('start-signed-out'), holds = core(undefined, undefined, snapshot), lock, lost, wallpaper, wallpaperThumb }: { snapshot?: Snapshot; holds?: Core; lock?: Partial<LockState>; lost?: boolean } & Pick<Options, 'wallpaper' | 'wallpaperThumb'> = {}) {
  const more = (what: keyof Others) => read(what, () => (holds.others ??= others())[what]);
  const read = (what: 'setup' | 'plugins' | keyof Others, now: () => unknown) => () => {
    holds.reads.push(what);
    return holds.fails?.[what]?.clone() ?? now();
  };
  const opened = await openLine(snapshot, { lock, lost, wallpaper, wallpaperThumb, setup: () => holds.view, gets: { '/api/setup': read('setup', () => holds.view), '/api/plugins?with=page': read('plugins', () => holds.catalogue),
    '/api/settings/phone': more('phone'), '/api/settings/pin': more('pin'), '/api/backup': more('backup'), '/api/tablet': more('tablet'), '/api/reset': more('reset'), '/api/setup/notifications/sim': more('notify') } });
  const { page } = opened;
  // The first screen reads the setup for itself. From here on it is Settings that asks.
  holds.reads.length = 0;
  page.click(page.button('Settings'));
  // The first page of a file is loaded and built now: on a busy PC that takes its time.
  const until = async (ms: number, there: () => boolean) => { for (const end = Date.now() + ms; !there() && Date.now() < end;) await tick(); };
  await until(20_000, () => page.all('.wl-page-settings').length > 0);
  await until(3000, () => !!(page.all('.wl-page-settings__problem, .wl-page-settings__none').length || (page.all('#window-onTop').length && page.all('[data-press^="plg."]').length)));
  await tick();
  // The way here leads over the first screen, which looks once whether the pilot is signed in. That is no press of Settings.
  const checks = opened.sent.filter((s) => s.url === '/api/sessions/check');
  if (checks.length > 1) throw new Error('The sign-ins were looked at more than once.');
  for (const one of checks) opened.sent.splice(opened.sent.indexOf(one), 1);
  /** The row with this key, or with this label in the group. */
  const row = (key: string): HTMLElement => {
    const name = document.getElementById(key);
    if (!name) throw new Error(`no row ${key}: ${page.all('.wl-row__name').map((n) => n.id).join(', ')}`);
    return name.closest<HTMLElement>('.wl-row')!;
  };
  /** A control in a row, not in the rows under it: by its press, and its text where there are two. */
  const control = (key: string, press: string, text?: string) => [...row(key).querySelectorAll<HTMLElement>(`[data-press="${press}"]`)].find((c) => c.closest('.wl-row') === row(key) && c.tagName !== 'INPUT' && (text === undefined || c.textContent === text));
  const press = async (key: string, id: string, text?: string) => {
    const one = control(key, id, text);
    if (!one) throw new Error(`no ${id} in ${key}`);
    page.click(one);
    await tick();
  };
  /** Opens a section from the list, by its name. */
  const section = (name: string) => page.click(page.all('.wl-sections__entry').find((e) => e.textContent === name)!);
  return { ...opened, holds, row, control, press, section, text: (key: string) => row(key).textContent ?? '', type: (key: string, value: string) => type(row(key).querySelector('input')!, value) };
}
/** Opens every account, its steps and every plugin. */
export async function allOpen(page: Page) {
  for (const press of ['acct.open', 'plg.details', 'acct.where']) for (const one of page.all(`[data-press="${press}"][aria-expanded="false"]`)) page.click(one);
  await tick();
}
export { tick };
/** Whether a row says that only the PC changes it: its sign stands there with its word and no control beside it, and its group tells once, in words, what that is. */
export function onlyOnPc(row: Element): boolean {
  const own = (what: string) => [...row.querySelectorAll(what)].filter((e) => e.closest('.wl-row') === row), group = row.closest('.wl-row-group')!.textContent!;
  return own('.wl-setting-rows__sign svg[role="img"][aria-label="Changed on the PC only."]').length === 1 && own('[role="switch"], [role="radiogroup"], input').length === 0
    && group.split(/Changed on the PC only\.|Change this on the PC\./).length === 2;
}
