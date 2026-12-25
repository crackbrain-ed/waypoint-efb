// The first start of the new look under jsdom, with a core of the test's: it keeps a version, saves what is sent and answers with the setup.
import type { LockState } from '../answer.ts';
import type { HistoryState, SetupView } from '../state.ts';
import { type } from './flows.ts';
import { document, type Page } from './dom.ts';
import { firstViews, ticked, type FirstView } from './firstViews.ts';
import { openLine, tick, type Sent } from './line.ts';

type Body = Record<string, unknown>;
export interface FirstCore {
  view: SetupView;
  /** Every request that was sent, in its order. */
  posts: [route: string, body: Body][];
  /** In place of the core's own answer, by the end of the route. */
  refuses: Record<string, { code: string; message: string } | undefined>;
  /** Another page has saved something. */
  save: (more: Partial<SetupView>) => void;
  /** Imported history: a change of the ID asks. */
  imported: boolean;
  /** Requests are left unanswered. */
  silent: boolean;
}
export const STALE = 'Your setup has changed since this page showed it. Nothing was saved: check it and try again.';
const idle: HistoryState = { hasId: true, state: 'idle', read: null, total: null, problem: null, preview: null, kept: null, added: null };

export async function openFirst(told: FirstView = firstViews.apps(), { lock, lost, gets, imported = false }: { lock?: Partial<LockState>; lost?: boolean; gets?: Record<string, () => unknown>; imported?: boolean } = {}) {
  let count = 1;
  const core: FirstCore = { view: { ...told.view, version: 'v1' }, posts: [], refuses: {}, save: (more) => { core.view = { ...core.view, ...more, version: `v${++count}` }; }, imported, silent: false };
  const opened = await openLine(told.snapshot, { lock: { here: told.device ? 'device' : 'pc', pinSet: !!told.pinSet, ...lock }, lost, setup: () => core.view,
    gets: { '/api/setup': () => core.view, '/api/plugins?with=page': () => told.catalogue, '/api/insights/history': () => idle, '/api/insights': () => ({ imported: null, now: '2026-01-10T10:00:00Z' }), ...gets } }), { page, sent } = opened;
  for (let i = 0; i < 300 && !page.all('.wl-page-first__question, .wl-page-first__problem').length; i++) await tick();
  await tick();

  const saves: Record<string, (b: Body) => Partial<SetupView>> = {
    scenarios: (b) => ({ scenarios: b.scenarios as string[] }), tools: (b) => ticked(core.view, b.ticked as string[]), name: (b) => ({ callMe: (b.name as string) || null }),
    airline: (b) => ({ airlineSite: b.value as string, airline: 'saved' }), 'airline/skip': () => ({ airlineSite: null, airline: 'skipped' }), 'airline/window': (b) => ({ bookForMe: b.on as boolean }),
    simbrief: (b) => ({ identifier: b.value as string, simbrief: 'saved', proof: { from: 'XEXA', to: 'XEXB', madeAt: '2026-01-10T10:00:30+00:00' }, proofProblem: null }), 'simbrief/skip': () => ({ identifier: null, simbrief: 'skipped', proof: null }),
    vatsim: (b) => ({ vatsimId: b.value as string, vatsim: 'saved' }), 'vatsim/skip': () => ({ vatsimId: null, vatsim: 'skipped' }),
    'starting/tool': (b) => ({ starting: { ...core.view.starting, tools: core.view.starting.tools.map((t) => (t.id === b.id ? { ...t, start: b.start as boolean } : t)) }, flows: Object.fromEntries(Object.entries(core.view.flows!).map(([id, all]) => [id, all.map((l) => (l.id === b.id ? { ...l, control: { ...l.control!, on: b.start as boolean } } : l))])) as SetupView['flows'] }),
  };
  /** Answers one request as the core does. */
  const answer = async ({ url, body, answer: give }: Sent) => {
    const b = (body ?? {}) as Body, step = url.replace('/api/setup/', '');
    core.posts.push([step, b]);
    const no = (code: string, message: string) => give({ error: { code, message } }, 409), why = core.refuses[step];
    if (why) return no(why.code, why.message);
    if (!url.startsWith('/api/setup/')) return give(url === '/api/settings/pin' ? { pinSet: true, lockAfterMinutes: 0, token: 'example' } : {});
    if (b.version !== core.view.version) return no('stale', STALE);
    if (step.startsWith('vatsim') && core.imported && core.view.vatsimId && !b.history) return no('history-question', 'Choose what happens to it.');
    if (b.history) core.imported = b.history === 'keep' && core.imported;
    core.save(saves[step]?.(b) ?? {});
    return give(core.view);
  };
  const settle = async () => {
    for (let quiet = 0; quiet < 3;) {
      const one = core.silent ? undefined : sent.shift();
      quiet = one ? 0 : quiet + 1;
      if (one) await answer(one); else await tick();
    }
  };
  const press = async (what: string | HTMLElement) => { page.click(typeof what === 'string' ? named(what) : what); await settle(); };
  const named = (text: string): HTMLElement => {
    const one = [...document.querySelectorAll<HTMLElement>('button')].find((b) => (b.getAttribute('aria-label') ?? b.textContent) === text);
    if (!one) throw new Error(`no "${text}": ${[...document.querySelectorAll('button')].map((b) => b.getAttribute('aria-label') ?? b.textContent).join(' | ')}`);
    return one;
  };
  const title = () => page.text('.wl-page-first__title');
  const field = () => page.find<HTMLInputElement>('.wl-page-first__question .wl-text-field__input');
  const write = (text: string) => type(field(), text);
  const next = () => press('Next');
  /** Goes on to a question without an answer. */
  const to = async (what: string) => { for (let i = 0; i < 12 && title() !== what; i++) await press(page.all('.wl-page-first__go button').some((b) => b.textContent === 'Next') ? 'Next' : 'Done'); if (title() !== what) throw new Error(`${title()} and not ${what}`); core.posts.length = 0; };
  return { ...opened, core, settle, press, named, title, field, write, next, to, words: () => page.text('.wl-page-first') };
}
/** The stops of the line, by their names and states. */
export const stops = (page: Page) => page.all('.wl-page-first__stop .wl-line-node').map((n) => `${n.querySelector('.wl-line-node__word')!.textContent} ${n.dataset?.state ?? n.getAttribute('data-state')}`);
/** Opens a view at its question. */
export async function openView(make: () => FirstView, options: Parameters<typeof openFirst>[1] = {}) {
  const told = make(), one = await openFirst(told, options), ask: Record<FirstView['at'], string> = { apps: '', name: 'What should wayPoint call you?', ways: 'How do you fly?', airline: "Your airline's site", planner: 'Your Example Plans name', network: 'Your ExNet ID', pin: 'A PIN' };
  if (ask[told.at]) await one.to(ask[told.at]);
  if (told.app) await one.press(one.page.find(`[data-opens="${told.app}"]`));
  return one;
}
export { tick };
